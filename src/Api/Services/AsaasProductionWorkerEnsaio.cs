using System.Text.Json;
using Infra.Data.Base;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace PVHSAUDE.Api.Services;

public enum AsaasProductionWorkerResultado
{
    SemEvento,
    Concluido,
    Pendente,
    Incerto
}

/// <summary>
/// Uma unidade de trabalho por chamada explicita, nao hospedada ou agendada.
/// Conexao SQL encerrada antes do GET ficticio; nenhuma baixa/estorno legado.
/// </summary>
public sealed class AsaasProductionWorkerEnsaio : IDisposable
{
    private const string Gate = "WorkerSimulationEnabled";
    private readonly IConfiguration config;
    private readonly Func<Context> contexto;
    private readonly AsaasProductionPortScope scope;
    private readonly HttpClient http;
    private readonly AsaasProductionConsultaClient consulta;

    private AsaasProductionWorkerEnsaio(IConfiguration config, Func<Context> contexto, AsaasProductionPortScope scope,
        HttpMessageHandler handler)
    {
        this.config = config;
        this.contexto = contexto;
        this.scope = scope;
        http = new HttpClient(handler, disposeHandler:false) { Timeout = Timeout.InfiniteTimeSpan };
        consulta = new AsaasProductionConsultaClient(http, scope.ConfigConsulta());
    }

    public static AsaasProductionWorkerEnsaio CriarEnsaio(IConfiguration config, Func<Context> contexto, HttpMessageHandler handler)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(handler);
        var scope = AsaasProductionPortScope.Exigir(config, Gate);
        if (handler is HttpClientHandler or SocketsHttpHandler or DelegatingHandler)
            throw new InvalidOperationException("Handler de rede nao permitido no worker de ensaio.");
        return new(config, contexto, scope, handler);
    }

    private async Task<T> Store<T>(Func<AsaasProductionFilaEnsaioStore, Task<T>> action)
    {
        scope.Revalidar(config, Gate);
        await using var db = contexto();
        return await action(AsaasProductionFilaEnsaioStore.CriarPersistenciaEnsaio(db, scope.Db, scope.Conta));
    }

    public async Task<AsaasProductionWorkerResultado> ProcessarUmAsync(CancellationToken ct)
    {
        try
        {
            scope.Revalidar(config, Gate);
            ct.ThrowIfCancellationRequested();
            var lease = await Store(x => x.ReservarProximoAsync(ct));
            if (lease is null) return AsaasProductionWorkerResultado.SemEvento;
            var snapshot = await Store(x => x.PrepararConsultaAsync(lease.EventoId, lease.LeaseId, ct));
            scope.Revalidar(config, Gate);
            var receipt = await consulta.ObservarEventoAsync(snapshot, ct);
            scope.Revalidar(config, Gate);
            // Decisao pode existir apos crash. O store apenas aceita nova consulta
            // do mesmo contexto/status com lease renovado e preserva decisao anterior.
            _ = await Store(x => x.RegistrarDecisaoWorkerAsync(receipt, ct));
            return await Store(x => x.AplicarEConcluirFluxoEnsaioAsync(receipt, ct))
                ? AsaasProductionWorkerResultado.Concluido : AsaasProductionWorkerResultado.Pendente;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        { return AsaasProductionWorkerResultado.Incerto; }
        catch (Exception e) when (e is InvalidOperationException or FormatException or ArgumentException or JsonException or
            SqlException or DbUpdateException or HttpRequestException or IOException or TimeoutException)
        {
            // Nenhum retry/falha automatica: lease fica reservado ate recuperacao
            // explicita, com decisao imutavel se a primeira transacao ja confirmou.
            return AsaasProductionWorkerResultado.Incerto;
        }
    }

    public Task<bool> RecuperarExpiradoAsync(string eventoId, CancellationToken ct) =>
        Store(x => x.RecuperarExpiradoAsync(eventoId, ct));

    public void Dispose() => http.Dispose();
}