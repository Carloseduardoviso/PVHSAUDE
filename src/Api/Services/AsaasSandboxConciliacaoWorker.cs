using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Processa em lotes a inbox financeira em ambiente de homologacao. Sem qualquer
/// emissao de cobranca ou credencial em logs. Flags independentes evitam ativacao
/// por acidente e permitem parar a rotina sem perder eventos.
/// </summary>
public sealed class AsaasSandboxConciliacaoWorker(
    IServiceScopeFactory scopes, IConfiguration config,
    ILogger<AsaasSandboxConciliacaoWorker> logger) : BackgroundService
{
    private bool Habilitado() =>
        config.GetValue<bool>("Asaas:Enabled") &&
        string.Equals(config["Asaas:Environment"], "Sandbox", StringComparison.Ordinal) &&
        config.GetValue<bool>("Asaas:SandboxWebhooksEnabled") &&
        config.GetValue<bool>("Asaas:SandboxFinancialPostingEnabled") &&
        config.GetValue<bool>("Asaas:SandboxWorkerEnabled") &&
        AsaasApiRequestPolicy.TemChaveSandbox(config);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            // Mesmo registrado, o worker nao faz consultas sem todas as flags.
            if (Habilitado())
            {
                try { await ProcessarLoteAsync(stoppingToken); }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                catch (Exception ex)
                {
                    // Nunca incluir evento, payload, URL, token, CPF ou credencial no log.
                    logger.LogWarning("Processamento Asaas Sandbox interrompido por falha da categoria {Categoria}.",
                        ex.GetType().Name);
                }
            }
            try { await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }

    public async Task<int> ProcessarLoteAsync(CancellationToken ct)
    {
        if (!Habilitado()) return 0;
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<Context>();
        var conciliador = scope.ServiceProvider.GetRequiredService<AsaasWebhookConciliador>();
        var financeiro = scope.ServiceProvider.GetRequiredService<AsaasBaixaFinanceiraService>();

        // Duas fases: primeiro eventos ja conciliados, depois pendentes da inbox.
        // Confirmacoes e estornos sao aplicados conforme status remoto autenticado.
        var eventos = await db.AsaasEventos.AsNoTracking()
            .Where(x =>
                x.AmbienteAsaas == AsaasEnvironmentPolicy.Sandbox &&
                (x.Tipo == "PAYMENT_RECEIVED" || x.Tipo == "PAYMENT_CONFIRMED" ||
                 x.Tipo == "PAYMENT_REFUNDED" || x.Tipo == "PAYMENT_REFUND_IN_PROGRESS") &&
                (x.ProcessadoEmUtc == null ||
                 ((x.Tipo == "PAYMENT_RECEIVED" || x.Tipo == "PAYMENT_CONFIRMED") &&
                   !db.AsaasBaixas.Any(b => b.AmbienteAsaas == AsaasEnvironmentPolicy.Sandbox && b.CobrancaAsaasId == x.CobrancaAsaasId)) ||
                 ((x.Tipo == "PAYMENT_REFUNDED" || x.Tipo == "PAYMENT_REFUND_IN_PROGRESS") &&
                   db.AsaasBaixas.Any(b => b.AmbienteAsaas == AsaasEnvironmentPolicy.Sandbox && b.CobrancaAsaasId == x.CobrancaAsaasId &&
                       b.EstornadoEmUtc == null))))
            .OrderBy(x => x.RecebidoEmUtc)
            .ThenBy(x => x.EventoId)
            .Select(x => new { x.EventoId, x.ProcessadoEmUtc })
            .Take(50).ToListAsync(ct);

        var total = 0;
        foreach (var evento in eventos)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                if (!evento.ProcessadoEmUtc.HasValue &&
                    !await conciliador.ConciliarAsync(evento.EventoId, ct))
                    continue;
                if (await financeiro.AplicarAsync(evento.EventoId, ct)) total++;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                // Prossegue com outros eventos: erro de um provedor nao bloqueia lote.
                logger.LogWarning("Evento financeiro do Sandbox pendente de nova tentativa: {Categoria}.",
                    ex.GetType().Name);
            }
        }
        return total;
    }
}
