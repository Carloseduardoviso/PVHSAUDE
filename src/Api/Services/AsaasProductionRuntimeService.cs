using System.Text.Json;
using Infra.Data.Base;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Infra.Auth.Interface;

namespace PVHSAUDE.Api.Services;

public sealed record AsaasProductionCheckoutResult(string Estado,string? PagamentoId,string? UrlHospedada);

/// <summary>Servicos runtime segregados. O gate global impede qualquer operacao real.
/// Validacao usa o mesmo caminho, exclusivamente GUID LocalDB e transporte terminal ficticio.
/// Criacao de cobranca nao e confirmacao de pagamento.</summary>
public sealed partial class AsaasProductionRuntimeService
{
    private readonly IConfiguration config;
    private readonly Func<Context> contexto;
    private readonly Func<HttpMessageHandler>? handler;
    private readonly bool validacao;

    public AsaasProductionRuntimeService(IConfiguration config,DbContextOptions<Context> options,IAccount account)
        :this(config,()=>new Context(options,account),null,false) {}
    private AsaasProductionRuntimeService(IConfiguration config,Func<Context> contexto,Func<HttpMessageHandler>? handler,bool validacao)
    {this.config=config;this.contexto=contexto;this.handler=handler;this.validacao=validacao;}

    public static AsaasProductionRuntimeService CriarValidacao(IConfiguration config,Func<Context> contexto,Func<HttpMessageHandler> handler)
    {
        ArgumentNullException.ThrowIfNull(contexto); ArgumentNullException.ThrowIfNull(handler);
        _=AsaasProductionRuntimeScope.Exigir(config,true);
        return new(config,contexto,handler,true);
    }
    private AsaasProductionRuntimeScope Scope(string capacidade)=>AsaasProductionRuntimeScope.Exigir(config,validacao,capacidade);
    private AsaasProductionHttpEmissaoClient Http(AsaasProductionRuntimeScope scope)
    {
        _=scope.Revalidar(config);
        var h=handler?.Invoke();
        try {return AsaasProductionHttpEmissaoClient.CriarComEscopo(config,contexto,scope,h);}
        catch {h?.Dispose();throw;}
    }

    private async Task<T> Reserva<T>(AsaasProductionRuntimeScope scope,Func<AsaasProductionReservaEnsaioStore,Task<T>> action)
    {
        _=scope.Revalidar(config); await using var ctx=contexto();
        return await action(AsaasProductionReservaEnsaioStore.CriarRuntime(ctx,scope,config));
    }

    public Task<AsaasProductionCheckoutResult> EmitirAdesaoAsync(Guid solicitacao,Guid adesao,decimal valor,
        DateTime vencimento,string meio,CancellationToken ct) =>
        EmitirCoreAsync(solicitacao,x=>x.ReservarAdesaoAsync(solicitacao,adesao,valor,vencimento,meio,ct),ct);

    public Task<AsaasProductionCheckoutResult> EmitirMensalidadeAsync(Guid solicitacao,Guid mensalidade,Guid titular,
        decimal valor,DateTime vencimento,string meio,CancellationToken ct) =>
        EmitirCoreAsync(solicitacao,x=>x.ReservarMensalidadeAsync(solicitacao,mensalidade,titular,valor,vencimento,meio,ct),ct);

    private async Task<AsaasProductionCheckoutResult> EmitirCoreAsync(Guid solicitacao,
        Func<AsaasProductionReservaEnsaioStore,Task<Guid>> reservar,CancellationToken ct,AsaasProductionRuntimeScope? escopo=null)
    {
        var scope=escopo??Scope("Emission");
        if(!scope.Validacao&&scope.Autoridade is null)throw new InvalidOperationException("Checkout Production exige autoridade de origem.");
        _=await Reserva(scope,reservar);
        var ticket=await Reserva(scope,x=>x.PrepararEmissaoSimuladaAsync(solicitacao,ct));
        if(ticket is null)
        {
            var atual=await Reserva(scope,x=>x.ResultadoRuntimeAsync(solicitacao,ct));
            if(atual.Estado=="Criada") return atual; // replay: nenhum HTTP
            using var read=Http(scope);
            var obs=await read.BuscarResultadoIncertoAsync(solicitacao,ct);
            _=await Reserva(scope,x=>x.ConciliarResultadoAsync(solicitacao,obs,ct));
            return await Reserva(scope,x=>x.ResultadoRuntimeAsync(solicitacao,ct));
        }
        using var http=Http(scope);
        var emissao=await http.EmitirAsync(ticket,ct);
        _=await Reserva(scope,x=>x.VincularEmissaoSimuladaAsync(solicitacao,emissao,ct));
        var vinculo=await Reserva(scope,x=>x.ResultadoRuntimeAsync(solicitacao,ct));
        return vinculo; // URLs somente do GET checkout autorizado.
    }

    public async Task<int> ReceberAsync(HttpRequest request,CancellationToken ct)
    {
        try
        {
            var scope=Scope("Ingress");
            return await AsaasProductionIngressEnsaio.CriarRuntime(config,contexto,scope).ReceberAsync(request,ct);
        }
        catch(Exception e) when(e is InvalidOperationException or FormatException)
        { return StatusCodes.Status503ServiceUnavailable; }
    }

    private async Task<T> Fila<T>(AsaasProductionRuntimeScope scope,Func<AsaasProductionFilaEnsaioStore,Task<T>> action)
    {
        _=scope.Revalidar(config); await using var ctx=contexto();
        return await action(AsaasProductionFilaEnsaioStore.CriarRuntime(ctx,scope,config));
    }

    public async Task<AsaasProductionWorkerResultado> ProcessarUmAsync(CancellationToken ct)
    {
        try
        {
            var scope=Scope("Worker");
            _=await Fila(scope,x=>x.RecuperarProximoExpiradoAsync(ct));
            var lease=await Fila(scope,x=>x.ReservarProximoAsync(ct));
            if(lease is null) return AsaasProductionWorkerResultado.SemEvento;
            var snapshot=await Fila(scope,x=>x.PrepararConsultaAsync(lease.EventoId,lease.LeaseId,ct));
            using var http=Http(scope);
            var receipt=await http.ObservarEventoRuntimeAsync(snapshot,ct);
            _=await Fila(scope,x=>x.RegistrarDecisaoWorkerAsync(receipt,ct));
            return await Fila(scope,x=>x.AplicarEConcluirFluxoEnsaioAsync(receipt,ct))
                ?AsaasProductionWorkerResultado.Concluido:AsaasProductionWorkerResultado.Pendente;
        }
        catch(OperationCanceledException) when(!ct.IsCancellationRequested){return AsaasProductionWorkerResultado.Incerto;}
        catch(Exception e) when(e is InvalidOperationException or FormatException or ArgumentException or JsonException or
            SqlException or DbUpdateException or HttpRequestException or IOException or TimeoutException)
        {return AsaasProductionWorkerResultado.Incerto;}
    }
}