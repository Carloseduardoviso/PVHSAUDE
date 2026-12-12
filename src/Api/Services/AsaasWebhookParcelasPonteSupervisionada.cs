using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Domain.Entities;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Ponte supervisionada e sem efeitos financeiros: transcreve somente id,
/// tipo e ID da parcela de um envelope cifrado e integro para a inbox financeira.
/// Nao marca pagamento como recebido, nao conclui lease e nao libera carteirinha.
/// </summary>
public sealed class AsaasWebhookParcelasPonteSupervisionada(
    Context db, IConfiguration config, AsaasWebhookInspecaoSupervisionada inspecao)
{
    public bool Habilitado => inspecao.Habilitado &&
        config.GetValue<bool>("Asaas:Sandbox:InstallmentBridgeEnabled");

    public async Task<AsaasPonteParcelasResultado> EncaminharAsync(
        AsaasEventoFilaReserva reserva, CancellationToken ct)
    {
        if (!Habilitado) throw new InvalidOperationException("Ponte de parcelas desabilitada.");
        if (reserva.LeaseId == Guid.Empty || reserva.Tentativas is < 1 or > 3 ||
            string.IsNullOrWhiteSpace(reserva.EventoId) || reserva.EventoId.Length > 150)
            throw new ArgumentException("Reserva de fila invalida.");

        var inspecionada = await inspecao.InspecionarAsync(reserva, ct);
        if (!inspecionada.IntegridadeValida ||
            inspecionada.Classificacao != "RevisaoFinanceira" ||
            inspecionada.Tentativas != reserva.Tentativas)
            return new("RevisaoNecessaria", false);

        var fonte = await (
            from f in db.AsaasEventosFila.AsNoTracking()
            join e in db.AsaasEventosRecepcao.AsNoTracking() on f.EventoId equals e.EventoId
            where f.EventoId == reserva.EventoId && f.AmbienteAsaas == "Sandbox" &&
                e.AmbienteAsaas == "Sandbox" && f.Estado == AsaasEventoFila.Reservado &&
                f.LeaseId == reserva.LeaseId && f.LeaseAteUtc > DateTime.UtcNow &&
                f.Tentativas == reserva.Tentativas
            select new { e.EventoId, e.Tipo, e.PayloadHash, e.PayloadCifrado }
        ).SingleOrDefaultAsync(ct);
        if (fonte is null || !AsaasParcelasEventoPolicy.Suportado(fonte.Tipo))
            return new("EventoNaoElegivel", false);

        byte[] chave = [];
        byte[]? claro = null;
        try
        {
            chave = Convert.FromBase64String(
                config["Asaas:Sandbox:WebhookInboxEncryptionKey"] ?? "");
            if (chave.Length != 32) return new("ConfiguracaoInvalida", false);
            var pacote = Convert.FromBase64String(fonte.PayloadCifrado);
            if (pacote.Length is < 28 or > 65536)
                return new("EnvelopeInvalido", false);
            claro = new byte[pacote.Length - 28];
            using (var aes = new AesGcm(chave, 16))
                aes.Decrypt(pacote.AsSpan(0, 12), pacote.AsSpan(28),
                    pacote.AsSpan(12, 16), claro,
                    Encoding.UTF8.GetBytes("Sandbox|" + fonte.EventoId + "|" + fonte.Tipo));
            using var doc = JsonDocument.Parse(claro, new JsonDocumentOptions { MaxDepth = 32 });
            var (id, tipo, categoria) = AsaasWebhookRecepcaoGenerica.Classify(doc.RootElement);
            if (id != fonte.EventoId || tipo != fonte.Tipo || categoria != "Payment" ||
                AsaasWebhookFingerprint.Calculate(doc.RootElement) != fonte.PayloadHash)
                return new("IntegridadeDivergente", false);
            if (!doc.RootElement.TryGetProperty("payment", out var payment) ||
                payment.ValueKind != JsonValueKind.Object ||
                !payment.TryGetProperty("id", out var idPagamento) ||
                idPagamento.ValueKind != JsonValueKind.String)
                return new("PagamentoAusente", false);
            var pagamento = idPagamento.GetString();
            if (string.IsNullOrWhiteSpace(pagamento) || pagamento.Length > 100 ||
                !pagamento.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'))
                return new("PagamentoInvalido", false);

            // IDs so sao aceitos para parcelas ja autenticadas e ligadas a um grupo.
            var pertence = await (
                from p in db.AsaasParcelas.AsNoTracking()
                join v in db.AsaasCobrancas.AsNoTracking()
                    on p.AsaasCobrancaVinculoId equals v.Id
                where p.PagamentoAsaasId == pagamento && p.AmbienteAsaas == "Sandbox" &&
                    v.AmbienteAsaas == "Sandbox" && v.Estado == "Criada" &&
                    v.ParcelamentoAsaasId == p.ParcelamentoAsaasId &&
                    v.QuantidadeParcelas > 1
                select p.Id
            ).AnyAsync(ct);
            if (!pertence) return new("ParcelaDesconhecida", false);

            var encontrado = await db.AsaasEventos.AsNoTracking()
                .SingleOrDefaultAsync(x => x.EventoId == id, ct);
            if (encontrado is not null)
                return encontrado.AmbienteAsaas == "Sandbox" &&
                    encontrado.CobrancaAsaasId == pagamento &&
                    encontrado.Tipo == tipo
                    ? new("JaEncaminhado", false)
                    : new("ConflitoEvento", false);
            db.AsaasEventos.Add(new AsaasEventoWebhook(id, tipo, pagamento));
            try
            {
                await db.SaveChangesAsync(ct);
                return new("Encaminhado", true);
            }
            catch (DbUpdateException ex) when (Duplicado(ex))
            {
                db.ChangeTracker.Clear();
                var outro = await db.AsaasEventos.AsNoTracking()
                    .SingleOrDefaultAsync(x => x.EventoId == id, ct);
                return outro?.AmbienteAsaas == "Sandbox" &&
                    outro.CobrancaAsaasId == pagamento && outro.Tipo == tipo
                    ? new("JaEncaminhado", false)
                    : new("ConflitoEvento", false);
            }
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException
            or JsonException or ArgumentException)
        {
            return new("EnvelopeInvalido", false);
        }
        finally
        {
            if (claro is not null) CryptographicOperations.ZeroMemory(claro);
            if (chave.Length > 0) CryptographicOperations.ZeroMemory(chave);
        }
    }

    private static bool Duplicado(DbUpdateException ex)
    {
        for (var e = ex.InnerException; e is not null; e = e.InnerException)
            if (e is Microsoft.Data.SqlClient.SqlException sql && sql.Number is 2601 or 2627)
                return true;
        return false;
    }
}

public sealed record AsaasPonteParcelasResultado(string Estado, bool NovoEvento);
