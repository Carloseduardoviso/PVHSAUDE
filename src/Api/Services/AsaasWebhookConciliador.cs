using System.Data;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Confere os eventos da inbox com a API autenticada do Asaas Sandbox.
/// Rejeita pagamentos sem vinculo ou divergentes. Nao gera baixa financeira.
/// Chamado apenas por worker controlado em etapa futura, sem rota publica.
/// </summary>
public sealed class AsaasWebhookConciliador(
    Context db, AsaasSandboxOperacoesClient asaas, IConfiguration config)
{
    public async Task<bool> ConciliarAsync(string eventoId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(eventoId) || eventoId.Length > 150)
            throw new ArgumentException("Evento invalido.", nameof(eventoId));
        if (!config.GetValue<bool>("Asaas:Enabled") ||
            !string.Equals(config["Asaas:Environment"], "Sandbox", StringComparison.Ordinal) ||
            !config.GetValue<bool>("Asaas:SandboxWebhooksEnabled") ||
            !AsaasApiRequestPolicy.TemChaveSandbox(config))
            throw new InvalidOperationException("Conciliacao Asaas Sandbox desabilitada.");

        // Leitura inicial sem efeitos. Transacao inicia apenas depois da consulta remota.
        var pendente = await db.AsaasEventos.AsNoTracking()
            .SingleOrDefaultAsync(x => x.EventoId == eventoId, ct)
            ?? throw new InvalidOperationException("Evento nao registrado na inbox.");
        pendente.ExigirAmbiente(AsaasEnvironmentPolicy.Sandbox);
        if (pendente.ProcessadoEmUtc.HasValue) return false;
        var cobrancaReferencia = await db.AsaasCobrancas.AsNoTracking()
            .Where(x => x.AmbienteAsaas == AsaasEnvironmentPolicy.Sandbox &&
                        x.CobrancaAsaasId == pendente.CobrancaAsaasId)
            .Select(x => new { x.ReferenciaExterna, x.QuantidadeParcelas })
            .SingleOrDefaultAsync(ct);
        // Nao conciliar a primeira parcela como pagamento avulso.
        if (cobrancaReferencia is null || cobrancaReferencia.QuantidadeParcelas > 1)
            return false;
        var referencia = cobrancaReferencia.ReferenciaExterna;

        // A resposta do Asaas e independente dos dados recebidos por webhook.
        var remoto = await asaas.BuscarCobrancaAsync(referencia, ct);
        if (remoto is null || remoto.Id != pendente.CobrancaAsaasId || remoto.Valor is null ||
            string.IsNullOrWhiteSpace(remoto.ClienteId) ||
            !AsaasEventoFinanceiroPolicy.Conciliavel(pendente.Tipo, remoto.Status))
            return false;

        // Lock transacional por evento para impedir que dois workers conciliem simultaneamente.
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var recurso = "Asaas:Webhook:" + eventoId;
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"DECLARE @resultado int; EXEC @resultado=sp_getapplock @Resource={recurso}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=10000; IF @resultado < 0 THROW 50015, 'Bloqueio webhook indisponivel.', 1;", ct);

        var evento = await db.AsaasEventos.SingleAsync(x => x.EventoId == eventoId, ct);
        evento.ExigirAmbiente(AsaasEnvironmentPolicy.Sandbox);
        if (evento.ProcessadoEmUtc.HasValue)
        {
            await tx.CommitAsync(ct);
            return false;
        }
        var cobranca = await db.AsaasCobrancas
            .SingleOrDefaultAsync(x => x.CobrancaAsaasId == evento.CobrancaAsaasId, ct);
        if (cobranca is not null) cobranca.ExigirAmbiente(AsaasEnvironmentPolicy.Sandbox);
        if (cobranca is null || cobranca.QuantidadeParcelas > 1 ||
            cobranca.ReferenciaExterna != remoto.ReferenciaExterna ||
            cobranca.Valor != remoto.Valor || cobranca.Estado != "Criada" ||
            (remoto.Meio is not null && remoto.Meio != cobranca.Meio))
            return false;

        // Vinculo explicito com o pagador do Asaas: titular ou intencao de venda.
        Guid? beneficiarioId = null;
        if (cobranca.MensalidadeId is Guid mensalidadeId)
            beneficiarioId = await db.Mensalidades.AsNoTracking()
                .Where(x => x.Id == mensalidadeId)
                .Select(x => (Guid?)x.Contrato.BeneficiarioId)
                .SingleOrDefaultAsync(ct);
        var cliente = await db.AsaasClientes.AsNoTracking().AnyAsync(x =>
            x.AmbienteAsaas == AsaasEnvironmentPolicy.Sandbox &&
            x.ClienteAsaasId == remoto.ClienteId &&
            (beneficiarioId.HasValue
                ? x.BeneficiarioId == beneficiarioId && x.IntencaoVendaId == null
                : x.IntencaoVendaId == cobranca.IntencaoVendaId && x.BeneficiarioId == null), ct);
        if (!cliente) return false;
        // Apenas registro de conciliação: nunca interpretar evento isolado como pagamento.
        evento.ConfirmarProcessamento();
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }
}
