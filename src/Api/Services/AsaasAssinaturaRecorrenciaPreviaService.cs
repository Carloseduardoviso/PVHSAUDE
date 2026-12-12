using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Domain.Enuns;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Planejamento de assinaturas Asaas Sandbox sem POST, tokens ou baixa financeira.
/// Um contrato local pode possuir mensalidades cobradas por outra origem;
/// nesses casos nunca sugerir migracao automatica para recorrencia.
/// </summary>
public sealed class AsaasAssinaturaRecorrenciaPreviaService(Context db, IConfiguration config)
{
    public bool Habilitado =>
        config.GetValue<bool>("Asaas:Enabled") &&
        string.Equals(config["Asaas:Environment"], "Sandbox", StringComparison.Ordinal) &&
        config.GetValue<bool>("Asaas:Sandbox:RecurringReviewEnabled");

    public async Task<AsaasAssinaturaRecorrenciaPreviaVm?> ConsultarAsync(
        Guid contratoId, CancellationToken ct)
    {
        if (!Habilitado)
            throw new InvalidOperationException("Previa de recorrencia Sandbox desabilitada.");
        if (contratoId == Guid.Empty)
            throw new ArgumentException("Contrato invalido.", nameof(contratoId));

        var contrato = await db.Contratos.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == contratoId, ct);
        if (contrato is null) return null;

        var bloqueios = new List<string>();
        var ciclo = contrato.Periodicidade switch
        {
            Periodicidade.Mensal => "MONTHLY",
            Periodicidade.Trimestral => "QUARTERLY",
            Periodicidade.Semestral => "SEMIANNUALLY",
            Periodicidade.Anual => "YEARLY",
            _ => ""
        };
        int meses = contrato.Periodicidade switch
        {
            Periodicidade.Mensal => 1,
            Periodicidade.Trimestral => 3,
            Periodicidade.Semestral => 6,
            Periodicidade.Anual => 12,
            _ => 0
        };

        if (contrato.DataCancelamento is not null)
            bloqueios.Add("ContratoCancelado");
        if (string.IsNullOrEmpty(ciclo) || meses == 0)
            bloqueios.Add("PeriodicidadeInvalida");
        if (contrato.Valor <= 0m ||
            decimal.Round(contrato.Valor, 2) != contrato.Valor)
            bloqueios.Add("ValorContratualInvalido");
        if (contrato.PrimeiroVencimento.Date < DateTime.UtcNow.Date)
            bloqueios.Add("PrimeiroVencimentoHistorico");

        if (await db.AsaasAssinaturas.AsNoTracking()
            .AnyAsync(x => x.ContratoId == contratoId, ct))
            bloqueios.Add("AssinaturaLocalPreexistente");

        var mensalidades = await db.Mensalidades.AsNoTracking()
            .Where(x => x.ContratoId == contratoId)
            .OrderBy(x => x.NumeroParcela)
            .Take(51)
            .Select(x => new
            {
                x.Id, x.NumeroParcela, x.Valor, x.DataVencimento,
                x.DataCancelamento
            }).ToArrayAsync(ct);

        if (mensalidades.Length == 0)
            bloqueios.Add("MensalidadesNaoGeradas");
        if (mensalidades.Length > 50)
            bloqueios.Add("LimiteDeConferenciaExcedido");
        if (meses != 0 && mensalidades.Length > 0 &&
            mensalidades.Where((x, i) =>
                x.NumeroParcela != i + 1 ||
                x.DataVencimento.Date != contrato.PrimeiroVencimento
                    .AddMonths(checked(i * meses)).Date ||
                x.Valor != contrato.Valor ||
                x.DataCancelamento is not null).Any())
            bloqueios.Add("CalendarioOuValorDivergente");

        var ids = mensalidades.Select(x => x.Id).ToArray();
        if (ids.Length > 0)
        {
            if (await db.AsaasCobrancas.AsNoTracking()
                .AnyAsync(x => x.MensalidadeId.HasValue &&
                    ids.Contains(x.MensalidadeId.Value), ct))
                bloqueios.Add("CobrancaAsaasPreexistente");
            if (await db.Pagamentos.AsNoTracking()
                .AnyAsync(x => ids.Contains(x.MensalidadeId), ct))
                bloqueios.Add("PagamentoManualPreexistente");
            if (await db.AsaasBaixas.AsNoTracking()
                .AnyAsync(x => x.MensalidadeId.HasValue &&
                    ids.Contains(x.MensalidadeId.Value), ct))
                bloqueios.Add("BaixaAsaasPreexistente");
        }

        var clientes = await db.AsaasClientes.AsNoTracking()
            .Where(x => x.BeneficiarioId == contrato.BeneficiarioId)
            .Select(x => new { x.AmbienteAsaas, x.ClienteAsaasId })
            .ToArrayAsync(ct);
        if (clientes.Length != 1 ||
            clientes[0].AmbienteAsaas != AsaasEnvironmentPolicy.Sandbox ||
            string.IsNullOrWhiteSpace(clientes[0].ClienteAsaasId))
            bloqueios.Add("ClienteAsaasSandboxNaoVinculado");

        // Apenas proposta comercial e conferencia do banco. Nao criar assinatura
        // antes de persistir seu ID, travar concorrencia e reconciliar webhooks.
        const bool emissaoAutorizada = false;
        return new AsaasAssinaturaRecorrenciaPreviaVm(
            contrato.Id, ciclo, contrato.Valor,
            contrato.PrimeiroVencimento.Date,
            mensalidades.Length, bloqueios.Count == 0, emissaoAutorizada,
            bloqueios.Count == 0
                ? "AguardandoPoliticaEHomologacaoDaAssinatura"
                : bloqueios[0],
            bloqueios);
    }
}

public sealed record AsaasAssinaturaRecorrenciaPreviaVm(
    Guid ContratoId, string CicloAsaas, decimal Valor,
    DateTime PrimeiroVencimento, int MensalidadesConferidas,
    bool CalendarioConferido, bool EmissaoAutorizada,
    string Estado, IReadOnlyList<string> Bloqueios);
