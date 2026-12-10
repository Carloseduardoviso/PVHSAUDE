using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Domain.Entities;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Recebimento idempotente. Grava apenas o evento para verificacao posterior
/// contra a API do Asaas. Nao altera pagamentos, carteirinhas ou mensalidades.
/// </summary>
public sealed class AsaasWebhookInbox(Context db, IConfiguration config)
{
    public bool ValidarToken(string? recebido)
    {
        if (!config.GetValue<bool>("Asaas:Enabled") ||
            !string.Equals(config["Asaas:Environment"], "Sandbox", StringComparison.Ordinal) ||
            !config.GetValue<bool>("Asaas:SandboxWebhooksEnabled"))
            return false;
        var esperado = config["Asaas:WebhookAuthToken"];
        if (string.IsNullOrEmpty(esperado) || esperado.Length is < 32 or > 255 ||
            esperado.Any(char.IsWhiteSpace) || string.IsNullOrEmpty(recebido) ||
            string.Equals(esperado, config["Asaas:ApiKey"], StringComparison.Ordinal) ||
            string.Equals(esperado, config["Asaas:Sandbox:ApiKey"], StringComparison.Ordinal))
            return false;
        var a = SHA256.HashData(Encoding.UTF8.GetBytes(esperado));
        var b = SHA256.HashData(Encoding.UTF8.GetBytes(recebido));
        return CryptographicOperations.FixedTimeEquals(a, b);
    }

    public async Task<bool> ReceberAsync(JsonElement payload, CancellationToken ct)
    {
        if (payload.ValueKind != JsonValueKind.Object)
            throw new ArgumentException("Payload invalido.", nameof(payload));
        var eventoId = LerString(payload, "id", 150);
        var tipo = LerString(payload, "event", 100);
        if (tipo is not ("PAYMENT_RECEIVED" or "PAYMENT_CONFIRMED" or
            "PAYMENT_REFUNDED" or "PAYMENT_REFUND_IN_PROGRESS"))
            throw new ArgumentException("Evento fora do escopo financeiro suportado.", nameof(payload));
        if (!payload.TryGetProperty("payment", out var pagamento) ||
            pagamento.ValueKind != JsonValueKind.Object)
            throw new ArgumentException("Evento sem pagamento.", nameof(payload));
        var cobrancaId = LerString(pagamento, "id", 100);
        // Campos opcionais de ambiente nunca autorizam troca da instancia.
        // A origem real e verificada por credencial e GET autenticado.
        if (payload.TryGetProperty("environment", out var ambienteRecebido) &&
            (ambienteRecebido.ValueKind != JsonValueKind.String ||
             ambienteRecebido.GetString() != AsaasEnvironmentPolicy.Sandbox))
            throw new ArgumentException("Ambiente de webhook divergente.", nameof(payload));
        if (pagamento.TryGetProperty("environment", out var ambientePagamento) &&
            (ambientePagamento.ValueKind != JsonValueKind.String ||
             ambientePagamento.GetString() != AsaasEnvironmentPolicy.Sandbox))
            throw new ArgumentException("Ambiente do pagamento divergente.", nameof(payload));

        // Usar SQL com insert e chave primaria unica. Concorrencia entre
        // instancias e controlada pelo banco, nao apenas pelo EF.
        var evento = new AsaasEventoWebhook(eventoId, tipo, cobrancaId);
        db.AsaasEventos.Add(evento);
        try
        {
            await db.SaveChangesAsync(ct);
            db.Entry(evento).State = EntityState.Detached;
            return true;
        }
        catch (DbUpdateException ex) when (EhDuplicidade(ex))
        {
            db.Entry(evento).State = EntityState.Detached;
            return false;
        }
    }

    private static bool EhDuplicidade(DbUpdateException ex)
    {
        for (var erro = ex.InnerException; erro is not null; erro = erro.InnerException)
            if (erro is Microsoft.Data.SqlClient.SqlException sql && sql.Number is 2601 or 2627)
                return true;
        return false;
    }

    private static string LerString(JsonElement valor, string nome, int maximo)
    {
        if (!valor.TryGetProperty(nome, out var campo) || campo.ValueKind != JsonValueKind.String)
            throw new ArgumentException("Campo ausente: " + nome);
        var texto = campo.GetString();
        if (string.IsNullOrWhiteSpace(texto) || texto.Length > maximo)
            throw new ArgumentException("Campo invalido: " + nome);
        return texto;
    }
}
