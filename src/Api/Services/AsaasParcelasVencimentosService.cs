using System.Data;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Atualizacao supervisionada de vencimentos individuais por GET autenticado.
/// Nenhuma escrita ou alteracao de status no Asaas; nunca baixa nem bloqueia carteira.
/// </summary>
public sealed class AsaasParcelasVencimentosService(
    Context db, AsaasSandboxOperacoesClient asaas, IConfiguration cfg)
{
    public bool Habilitado =>
        cfg.GetValue<bool>("Asaas:Enabled") &&
        cfg["Asaas:Environment"] == "Sandbox" &&
        cfg.GetValue<bool>("Asaas:Parcelamento:DueDateReviewSandboxEnabled") &&
        AsaasApiRequestPolicy.TemChaveSandbox(cfg);

    public async Task<AsaasParcelasVencimentosResumo> ConferirAsync(
        Guid vinculoId, CancellationToken ct)
    {
        if (!Habilitado)
            throw new InvalidOperationException("Conferencia de vencimentos Sandbox desabilitada.");
        if (vinculoId == Guid.Empty) throw new ArgumentException("Vinculo invalido.");

        var vinculo = await db.AsaasCobrancas.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == vinculoId, ct)
            ?? throw new InvalidOperationException("Vinculo nao localizado.");
        vinculo.ExigirAmbiente(AsaasEnvironmentPolicy.Sandbox);
        if (vinculo.Estado != "Criada" ||
            vinculo.QuantidadeParcelas is < 2 or > 12 ||
            vinculo.Meio != "CREDIT_CARD" ||
            vinculo.IntencaoVendaId is not Guid intencao ||
            string.IsNullOrWhiteSpace(vinculo.ParcelamentoAsaasId))
            throw new InvalidOperationException("Vinculo nao e um parcelamento confirmado.");
        var clienteId = await db.AsaasClientes.AsNoTracking()
            .Where(x => x.IntencaoVendaId == intencao &&
                x.AmbienteAsaas == AsaasEnvironmentPolicy.Sandbox)
            .Select(x => x.ClienteAsaasId).SingleOrDefaultAsync(ct);
        if (string.IsNullOrWhiteSpace(clienteId))
            throw new InvalidOperationException("Cliente Asaas nao vinculado.");

        var locais = await db.AsaasParcelas.AsNoTracking()
            .Where(x => x.AsaasCobrancaVinculoId == vinculoId)
            .OrderBy(x => x.Numero).ToListAsync(ct);
        if (locais.Count != vinculo.QuantidadeParcelas ||
            locais.Select(x => x.Numero).Distinct().Count() != locais.Count ||
            locais.Sum(x => x.Valor) != vinculo.Valor ||
            !Enumerable.Range(1, locais.Count).SequenceEqual(locais.Select(x => x.Numero)))
            throw new InvalidOperationException("Ledger incompleto ou inconsistente.");

        // A hora de inicio permite rejeitar uma consulta demorada que
        // tentaria sobrescrever dados confirmados por outra requisicao.
        var conferenciaIniciadaEmUtc = DateTime.UtcNow;
        var remotas = new List<AsaasParcelaRemota>(locais.Count);
        foreach (var local in locais)
        {
            local.ExigirAmbiente(AsaasEnvironmentPolicy.Sandbox);
            var remoto = await asaas.ConsultarParcelaAsync(local.PagamentoAsaasId, ct);
            if (remoto.Vencimento is not DateTime data ||
                data.Year is < 2000 or > 2100 ||
                remoto.Id != local.PagamentoAsaasId ||
                remoto.GrupoId != vinculo.ParcelamentoAsaasId ||
                remoto.Numero != local.Numero || remoto.Valor != local.Valor ||
                remoto.ClienteId != clienteId ||
                remoto.Meio != vinculo.Meio ||
                remoto.ReferenciaExterna != vinculo.ReferenciaExterna ||
                local.VencimentoConferido.HasValue &&
                    local.VencimentoConferido.Value != data)
                throw new InvalidOperationException("Vencimento ou identidade remota divergente.");
            remotas.Add(remoto);
        }

        // Nao salvar confirmacoes parciais: uma falha no ultimo GET impede
        // persistencia de todo o lote.
        await using var tx = await db.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted, ct);
        var recurso = "Asaas:Parcelas:" + vinculoId.ToString("N");
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"DECLARE @resultado int; EXEC @resultado=sp_getapplock @Resource={recurso}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=10000; IF @resultado < 0 THROW 50041, 'Bloqueio de vencimentos indisponivel.', 1;",
            ct);
        var registros = await db.AsaasParcelas
            .Where(x => x.AsaasCobrancaVinculoId == vinculoId)
            .OrderBy(x => x.Numero).ToListAsync(ct);
        if (registros.Count != remotas.Count)
            throw new InvalidOperationException("Ledger mudou durante a conferencia.");
        for (var i = 0; i < registros.Count; i++)
        {
            var local = registros[i];
            var remoto = remotas[i];
            if (local.PagamentoAsaasId != remoto.Id ||
                local.Numero != remoto.Numero || local.Valor != remoto.Valor ||
                local.ConferidoEmUtc >= conferenciaIniciadaEmUtc)
                throw new InvalidOperationException(
                    "Parcela mudou ou foi conferida por outra requisicao.");
            local.RegistrarVencimentoConferido(remoto.Vencimento!.Value, remoto.Status);
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new AsaasParcelasVencimentosResumo(
            vinculoId, registros.Count,
            registros.Count(x => x.StatusRemotoConferido == "OVERDUE" &&
                x.VencimentoConferido <
                    TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow,
                        TimeZoneInfo.FindSystemTimeZoneById("America/Porto_Velho")).Date),
            registros.Max(x => x.ConferidoEmUtc)!.Value);
    }
}
public sealed record AsaasParcelasVencimentosResumo(
    Guid VinculoId, int ParcelasConferidas, int ComStatusVencido,
    DateTime ConferidoEmUtc);
