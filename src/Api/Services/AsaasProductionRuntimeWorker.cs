using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace PVHSAUDE.Api.Services;

/// <summary>Worker limitado a unidade por ciclo, sem retry imediato, sem logging de payload.
/// Nunca e registrado nem executado enquanto o gate global estiver fechado.</summary>
public sealed class AsaasProductionRuntimeWorker(IServiceScopeFactory factory,IConfiguration config):BackgroundService
{
    internal static bool Habilitado(IConfiguration config) =>
        AsaasProductionRuntimePolicy.Avaliar(config).PodeOperar &&
        AsaasProductionRuntimePolicy.ExplicitamenteVerdadeiro(config["Asaas:Production:OperationalWorkerEnabled"]) &&
        AsaasProductionRuntimePolicy.ExplicitamenteVerdadeiro(config["Asaas:Production:OperationalFinancialPostingEnabled"]);
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(10));
        while(Habilitado(config) && await timer.WaitForNextTickAsync(stoppingToken))
        {
            if(!Habilitado(config)) return;
            await using var scope=factory.CreateAsyncScope();
            var runtime=scope.ServiceProvider.GetRequiredService<AsaasProductionRuntimeService>();
            _=await runtime.ProcessarUmAsync(stoppingToken);
        }
    }
}