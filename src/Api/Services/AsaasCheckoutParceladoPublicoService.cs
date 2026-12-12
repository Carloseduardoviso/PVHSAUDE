using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Domain.Enuns;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Emissao parcelada publica somente com opt-in Sandbox separado.
/// Valor/juros sao calculados da adesao no banco. Nunca recebe numero de cartao.
/// </summary>
public sealed class AsaasCheckoutParceladoPublicoService(
    Context db, AsaasAdesaoCheckoutService adesao,
    AsaasCobrancaReservaStore reservas, AsaasParcelamentoOrquestrador orquestrador,
    IConfiguration cfg)
{
    public bool Habilitado =>
        AsaasParcelamentoEmissaoPolicy.EscritaLiberada(cfg) &&
        cfg.GetValue<bool>("Asaas:SandboxPublicCheckoutEnabled") &&
        cfg.GetValue<bool>("Asaas:Parcelamento:PublicCheckoutSandboxEnabled") &&
        !string.IsNullOrWhiteSpace(cfg["Asaas:Parcelamento:VersaoPolitica"]) &&
        cfg["Asaas:Parcelamento:VersaoPolitica"]!.Length <= 80;

    public async Task<AsaasParcelamentoRemoto?> EmitirAsync(Guid intencaoId, int quantidade,
        decimal valorAceito, CancellationToken ct, string? versaoAceita = null)
    {
        if (!Habilitado)
            throw new InvalidOperationException("Checkout parcelado publico Sandbox indisponivel.");
        if (intencaoId == Guid.Empty || quantidade is < 2 or > 12 ||
            valorAceito <= 0m || decimal.Round(valorAceito,2) != valorAceito)
            throw new ArgumentException("Proposta parcelada invalida.");

        var politica = cfg["Asaas:Parcelamento:VersaoPolitica"];
        if (string.IsNullOrWhiteSpace(politica) || politica.Length > 80)
            throw new InvalidOperationException("Versao da politica comercial ausente.");
        if (!string.Equals(versaoAceita, politica, StringComparison.Ordinal))
            throw new InvalidOperationException(
                "Politica comercial mudou ou nao foi aceita. Atualize a cotacao.");

        var origem = await db.IntencoesVenda.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == intencaoId, ct)
            ?? throw new InvalidOperationException("Adesao inexistente.");
        if (origem.Status != StatusIntencaoVenda.AguardandoPagamento)
            throw new InvalidOperationException("Adesao nao aguarda pagamento.");
        var cotada = AsaasParcelamentoPolicy.Simular(origem.ValorTotal, cfg)
            .SingleOrDefault(x => x.Quantidade == quantidade)
            ?? throw new InvalidOperationException("Numero de parcelas nao permitido.");
        if (cotada.ValorTotal != valorAceito)
            throw new InvalidOperationException("Preco aceito diverge da politica vigente.");

        // Cadastro idempotente do cliente Asaas precede a reserva da cobranca.
        var cliente = await adesao.GarantirClienteAsync(intencaoId, ct);
        if (cliente is null) return null;
        await reservas.ReservarParcelamentoAdesaoAsync(intencaoId, quantidade,
            DateTime.UtcNow.Date.AddDays(5), politica, cfg, ct);
        return await orquestrador.ProcessarAsync(intencaoId, cliente.Id, ct);
    }
}
