using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

namespace PVHSAUDE.Api.Services;

public sealed partial class AsaasProductionRuntimeService
{
    internal AsaasProductionRuntimeScope EscopoCheckout(string tipo)=>Scope("Emission").ComCheckout(config,tipo);
    internal bool CheckoutDisponivel(string tipo)
    {
        try{_=EscopoCheckout(tipo);return true;}
        catch(Exception e)when(e is InvalidOperationException or FormatException){return false;}
    }

    private async Task<AsaasProductionRuntimeScope?> Autorizar(string tipo,string? token,Guid usuario,Guid mensalidade,CancellationToken ct)
    {
        var scope=EscopoCheckout(tipo);
        await using var ctx=contexto();await using var tx=await scope.AbrirAsync(ctx,config,ct);
        AsaasProductionCheckoutAuthority? autoridade=tipo=="PublicCheckout"?
            (AsaasCheckoutPublicoService.TokenValido(token)?await AsaasProductionCheckoutAuthority.PublicaAsync(ctx,AsaasCheckoutPublicoService.Hash(token!),ct):null):
            await AsaasProductionCheckoutAuthority.FamiliarAsync(ctx,usuario,mensalidade,ct);
        _=scope.Revalidar(config);await tx.CommitAsync(ct);
        return autoridade is null?null:scope.ComCheckout(config,tipo,autoridade);
    }

    private async Task<bool> GarantirCliente(AsaasProductionRuntimeScope scope,CancellationToken ct)
    {
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);deadline.CancelAfter(TimeSpan.FromSeconds(20));
        var store=new AsaasProductionClienteStore(contexto,scope,config);
        var claim=await store.PrepararAsync(deadline.Token);
        if(claim.Vinculado is not null)return true;
        using var http=Http(scope);
        var consulta=await http.BuscarClienteCheckoutAsync(claim,deadline.Token);
        var result=consulta.Encontrado;
        var atual=await store.RevalidarAsync(claim,deadline.Token);
        if(result is null)
        {
            if(atual.Vinculado is not null)return true;
            if(!claim.Primeira)return false;
            result=await http.CriarClienteCheckoutAsync(claim,consulta,deadline.Token);
        }
        await store.VincularAsync(claim,result,deadline.Token);
        return true;
    }

    private sealed record LinkSnapshot(AsaasProductionReferenceExpectation Local,string PagamentoId);
    private sealed record View(string Estado,decimal Valor,DateTime Vencimento,bool Existe,string? Meio,LinkSnapshot? Link);

    private async Task<LinkSnapshot?> LerLink(Context ctx,AsaasProductionRuntimeScope scope,AsaasCobrancaVinculo? cobranca,CancellationToken ct)
    {
        if(cobranca is null)return null;
        cobranca.ExigirAmbiente(AsaasEnvironmentPolicy.Production);
        if(cobranca.QuantidadeParcelas!=1||cobranca.ParcelamentoAsaasId is not null||cobranca.Estado!="Criada"||cobranca.CobrancaAsaasId is null)return null;
        // Baixa ativa ou estornada: a origem nao ganha uma nova cobranca/link.
        if(await ctx.AsaasBaixas.AsNoTracking().AnyAsync(x=>x.AsaasCobrancaVinculoId==cobranca.Id,ct))return null;
        var (cliente,titular)=await new AsaasProductionReservaEnsaioStore(ctx,scope.Db,scope.Conta).ValidarOrigemAsync(cobranca,null,ct,conciliacao:true);
        if(cobranca.SolicitacaoId==Guid.Empty||cobranca.ReferenciaExterna!="pvh-"+cobranca.SolicitacaoId.ToString("N")||
            cliente.ClienteAsaasId is not {Length: >4 and <=100} cid||!cid.StartsWith("cus_",StringComparison.Ordinal)||
            !cid.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_')||cobranca.Valor<=0||decimal.Round(cobranca.Valor,2)!=cobranca.Valor||
            cobranca.Meio is not ("PIX" or "BOLETO" or "CREDIT_CARD"))throw new InvalidOperationException("Link de cobranca Production invalido.");
        scope.ExigirOrigem(cobranca.IntencaoVendaId,cobranca.MensalidadeId,titular);
        return new(new AsaasProductionReferenceExpectation(scope.Db,scope.Conta,cobranca.Id,cobranca.SolicitacaoId,
            cobranca.MensalidadeId,cobranca.IntencaoVendaId,cliente.Id,titular,cliente.ClienteAsaasId!,cobranca.ReferenciaExterna,
            cobranca.Valor,cobranca.Vencimento,cobranca.Meio,cobranca.AtualizadoEmUtc),cobranca.CobrancaAsaasId);
    }

    private async Task<View?> LerView(AsaasProductionRuntimeScope scope,CancellationToken ct)
    {
        var a=scope.Autoridade??throw new InvalidOperationException("Checkout sem autoridade.");
        await using var ctx=contexto();await using var tx=await scope.AbrirAsync(ctx,config,ct);
        View? view;
        if(a.Adesao is Guid adesao)
        {
            var p=await ctx.IntencoesVenda.AsNoTracking().SingleAsync(x=>x.Id==adesao,ct);
            var c=await ctx.AsaasCobrancas.AsNoTracking().SingleOrDefaultAsync(x=>x.IntencaoVendaId==adesao,ct);
            c?.ExigirAmbiente("Production");
            view=new(p.Status.ToString(),p.ValorTotal,c?.Vencimento??DateTime.UtcNow.Date.AddDays(5),c is not null,c?.Meio,
                p.Status==StatusIntencaoVenda.AguardandoPagamento?await LerLink(ctx,scope,c,ct):null);
        }
        else
        {
            var mensalidade=await ctx.Mensalidades.AsNoTracking().Include(x=>x.Contrato).SingleOrDefaultAsync(x=>x.Id==a.Mensalidade,ct);
            if(mensalidade is null||mensalidade.Contrato.BeneficiarioId!=a.Titular||mensalidade.DataCancelamento is not null||
                mensalidade.Contrato.DataCancelamento is not null)return null;
            var manual=await ctx.Pagamentos.AsNoTracking().Where(x=>x.MensalidadeId==mensalidade.Id).ToListAsync(ct);
            var baixas=await ctx.AsaasBaixas.AsNoTracking().Where(x=>x.MensalidadeId==mensalidade.Id).ToListAsync(ct);
            foreach(var baixa in baixas)baixa.ExigirAmbiente("Production");
            var resumo=PVHSAUDE.Domain.Services.RegraFinanceira.Avaliar(mensalidade,manual,DateTime.UtcNow.AddHours(-4).Date,baixas);
            var c=await ctx.AsaasCobrancas.AsNoTracking().SingleOrDefaultAsync(x=>x.MensalidadeId==mensalidade.Id,ct);
            c?.ExigirAmbiente("Production");
            if(resumo.Saldo<=0)return null;
            view=new(resumo.Situacao.ToString(),resumo.Saldo,mensalidade.DataVencimento,c is not null,c?.Meio,await LerLink(ctx,scope,c,ct));
        }
        await scope.RevalidarAutoridadeAsync(ctx,config,ct);await tx.CommitAsync(ct);return view;
    }

    private async Task<string?> Link(AsaasProductionRuntimeScope scope,View view,CancellationToken ct)
    {
        if(view.Link is not { } e)return null;
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);deadline.CancelAfter(TimeSpan.FromSeconds(20));
        using var http=Http(scope);
        var link=await http.ConsultarLinkCheckoutAsync(e.Local,e.PagamentoId,deadline.Token);
        // Nunca entregar URL do POST ou de snapshot revogado/alterado.
        var atual=await LerView(scope,deadline.Token);
        if(atual!=view)throw new InvalidOperationException("Checkout alterado durante consulta.");
        deadline.Token.ThrowIfCancellationRequested();return link;
    }
    private static void ValidarMeio(string meio)
    {if(meio is not ("PIX" or "BOLETO" or "CREDIT_CARD"))throw new ArgumentException("Meio invalido.");}

    internal async Task<CheckoutPublicoSituacao?> ConsultarPublicoAsync(string? token,CancellationToken ct)
    {
        if(!CheckoutDisponivel("PublicCheckout"))return null;
        var scope=await Autorizar("PublicCheckout",token,default,default,ct);
        return scope is null?null:await ConsultarPublico(scope,ct);
    }
    private async Task<CheckoutPublicoSituacao?> ConsultarPublico(AsaasProductionRuntimeScope scope,CancellationToken ct)
    {
        var v=await LerView(scope,ct);if(v is null)return null;
        var url=await Link(scope,v,ct);
        return new(v.Estado,v.Valor,url,url is null?null:v.Meio,AmbienteAsaas:"Production");
    }
    internal async Task<CheckoutPublicoSituacao?> EmitirPublicoAsync(string? token,string meio,CancellationToken ct)
    {
        ValidarMeio(meio);
        if(!CheckoutDisponivel("PublicCheckout"))return null;
        var scope=await Autorizar("PublicCheckout",token,default,default,ct);
        if(scope?.Autoridade?.Adesao is not Guid adesao)return null;
        var v=await LerView(scope,ct);
        if(v is null||v.Estado!=StatusIntencaoVenda.AguardandoPagamento.ToString())return null;
        if(v.Existe&&v.Meio!=meio)throw new InvalidOperationException("Cobranca com outro meio.");
        if(!await GarantirCliente(scope,ct))return await ConsultarPublico(scope,ct);
        _=await EmitirCoreAsync(adesao,x=>x.ReservarAdesaoAsync(adesao,adesao,v.Valor,v.Vencimento,meio,ct),ct,scope);
        return await ConsultarPublico(scope,ct);
    }
    internal async Task<CheckoutMensalidadeResumoVm?> ResumoMensalidadeAsync(Guid user,Guid mensal,CancellationToken ct)
    {
        if(!CheckoutDisponivel("MensalidadeCheckout"))return null;
        var scope=await Autorizar("MensalidadeCheckout",null,user,mensal,ct);
        var v=scope is null?null:await LerView(scope,ct);
        return v is null?null:new(mensal,v.Valor,v.Vencimento,v.Existe,v.Meio,!v.Existe,"Production");
    }
    internal async Task<CheckoutMensalidadeResumoVm?> ConfirmarMensalidadeAsync(Guid user,Guid mensal,string meio,CancellationToken ct)
    {
        ValidarMeio(meio);
        if(!CheckoutDisponivel("MensalidadeCheckout"))return null;
        var scope=await Autorizar("MensalidadeCheckout",null,user,mensal,ct);
        if(scope?.Autoridade?.Titular is not Guid titular)return null;
        var v=await LerView(scope,ct);if(v is null)return null;
        if(v.Existe&&v.Meio!=meio)throw new InvalidOperationException("Cobranca com outro meio.");
        if(await GarantirCliente(scope,ct))
            _=await EmitirCoreAsync(mensal,x=>x.ReservarMensalidadeAsync(mensal,mensal,titular,v.Valor,v.Vencimento,meio,ct),ct,scope);
        var atual=await LerView(scope,ct);
        return atual is null?null:new(mensal,atual.Valor,atual.Vencimento,atual.Existe,atual.Meio,!atual.Existe,"Production");
    }
    internal async Task<AsaasSegundaViaBeneficiarioVm?> SegundaViaAsync(Guid user,Guid mensal,CancellationToken ct)
    {
        if(!CheckoutDisponivel("SecondVia"))return null;
        var scope=await Autorizar("SecondVia",null,user,mensal,ct);
        if(scope is null)return null;
        var v=await LerView(scope,ct);if(v?.Link is null)return null;
        var url=await Link(scope,v,ct);
        return url is null?null:new("Aguardando pagamento",v.Valor,v.Meio!,url,AmbienteAsaas:"Production");
    }
}