using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Domain.Entities;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Inspecao somente leitura e supervisionada de envelopes da inbox generica.
/// Nunca executa efeitos financeiros e nunca devolve payload, token ou PII.
/// </summary>
public sealed class AsaasWebhookInspecaoSupervisionada(
    Context db, IConfiguration config, AsaasWebhookRecepcaoGenerica inbox)
{
    public bool Habilitado => inbox.Habilitado &&
        config.GetValue<bool>("Asaas:Sandbox:QueueReservationEnabled") &&
        config.GetValue<bool>("Asaas:Sandbox:QueueRecoveryEnabled") &&
        config.GetValue<bool>("Asaas:Sandbox:SupervisedInspectionEnabled");

    public async Task<AsaasWebhookInspecaoResultado> InspecionarAsync(
        AsaasEventoFilaReserva reserva, CancellationToken ct)
    {
        if (!Habilitado) throw new InvalidOperationException("Inspecao supervisionada desabilitada.");
        if (reserva.LeaseId == Guid.Empty ||
            string.IsNullOrWhiteSpace(reserva.EventoId) || reserva.EventoId.Length > 150)
            throw new ArgumentException("Reserva invalida.", nameof(reserva));

        // Banco e autoridade do lease; nao confiar em dados do chamador.
        var situacao = await (
            from fila in db.AsaasEventosFila.AsNoTracking()
            join envelope in db.AsaasEventosRecepcao.AsNoTracking()
                on fila.EventoId equals envelope.EventoId
            where fila.EventoId == reserva.EventoId &&
                fila.AmbienteAsaas == "Sandbox" &&
                envelope.AmbienteAsaas == "Sandbox" &&
                fila.Estado == AsaasEventoFila.Reservado &&
                fila.LeaseId == reserva.LeaseId &&
                fila.LeaseAteUtc > DateTime.UtcNow
            select new
            {
                envelope.EventoId, envelope.Tipo, envelope.Categoria,
                envelope.PayloadHash, envelope.PayloadCifrado,
                fila.Tentativas
            }).SingleOrDefaultAsync(ct);

        if (situacao is null)
            return new("ReservaInvalida", "Nenhum", false, 0);

        byte[] key;
        try { key = Convert.FromBase64String(
            config["Asaas:Sandbox:WebhookInboxEncryptionKey"] ?? ""); }
        catch (FormatException) { return new("ConfiguracaoInvalida", "Nenhum", false, situacao.Tentativas); }
        if (key.Length != 32)
            return new("ConfiguracaoInvalida", "Nenhum", false, situacao.Tentativas);

        byte[]? plaintext = null;
        try
        {
            var packed = Convert.FromBase64String(situacao.PayloadCifrado);
            if (packed.Length < 28 || packed.Length > 65536)
                return new("EnvelopeInvalido", "Nenhum", false, situacao.Tentativas);
            plaintext = new byte[packed.Length - 28];
            var aad = Encoding.UTF8.GetBytes("Sandbox|" + situacao.EventoId + "|" + situacao.Tipo);
            using (var aes = new AesGcm(key, 16))
                aes.Decrypt(packed.AsSpan(0, 12), packed.AsSpan(28),
                    packed.AsSpan(12, 16), plaintext, aad);
            using var doc = JsonDocument.Parse(plaintext, new JsonDocumentOptions { MaxDepth = 32 });
            var (id, tipo, categoria) = AsaasWebhookRecepcaoGenerica.Classify(doc.RootElement);
            var hash = AsaasWebhookFingerprint.Calculate(doc.RootElement);
            if (!string.Equals(id, situacao.EventoId, StringComparison.Ordinal) ||
                !string.Equals(tipo, situacao.Tipo, StringComparison.Ordinal) ||
                !string.Equals(categoria, situacao.Categoria, StringComparison.Ordinal) ||
                !string.Equals(hash, situacao.PayloadHash, StringComparison.Ordinal))
                return new("IntegridadeDivergente", "Nenhum", false, situacao.Tentativas);

            // Sem confirmacao automatica. Eventos de pagamento vao apenas para analise humana.
            var classificacao = categoria switch
            {
                "Payment" or "Subscription" or "Checkout" or "PixAutomatic"
                    or "PixCredit" or "Invoice" => "RevisaoFinanceira",
                "Unknown" => "RevisaoDesconhecido",
                _ => "RevisaoOperacional"
            };
            return new("IntegridadeValidada", classificacao, true, situacao.Tentativas);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException
            or JsonException or ArgumentException or DecoderFallbackException)
        {
            return new("EnvelopeInvalido", "Nenhum", false, situacao.Tentativas);
        }
        finally
        {
            if (plaintext is not null) CryptographicOperations.ZeroMemory(plaintext);
            CryptographicOperations.ZeroMemory(key);
        }
    }
}

public sealed record AsaasWebhookInspecaoResultado(
    string Status, string Classificacao, bool IntegridadeValida, int Tentativas);
