using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

namespace PVHSAUDE.Api.Services;

// Dados minimos em memoria, sem serializacao/log. DTO de checkout nao fornece
// nome/CPF para a chamada remota: ambos sao resolvidos da origem persistida.
internal sealed record AsaasProductionClienteClaim(Guid Id,Guid? Adesao,Guid? Titular,
    string Nome,string Cpf,DateTime? Tentativa,bool Primeira,string? Vinculado)
{
    private int consumido;
    internal void Consumir(){if(!Primeira||Interlocked.Exchange(ref consumido,1)!=0)throw new InvalidOperationException("Tentativa cliente nao autoriza envio.");}
    internal string Referencia=>"pvh-cliente-"+Id.ToString("N");
    public override string ToString()=>"Snapshot cliente Production";
    internal bool Mesmo(AsaasProductionClienteClaim x)=>Id==x.Id&&Adesao==x.Adesao&&Titular==x.Titular&&
        Nome==x.Nome&&Cpf==x.Cpf&&Tentativa==x.Tentativa;
}

internal sealed class AsaasProductionClienteConsulta
{
    internal AsaasClienteResumo? Encontrado {get;}
    private readonly AsaasProductionClienteClaim claim;
    private readonly AsaasProductionRuntimeScope scope;
    private readonly long inicio=System.Diagnostics.Stopwatch.GetTimestamp();
    internal AsaasProductionClienteConsulta(AsaasProductionClienteClaim claim,AsaasProductionRuntimeScope scope,AsaasClienteResumo? encontrado)
    {this.claim=claim;this.scope=scope;Encontrado=encontrado;}
    internal void Consumir(AsaasProductionClienteClaim esperado,AsaasProductionRuntimeScope atual)
    {
        if(Encontrado is not null||!ReferenceEquals(scope,atual)||!ReferenceEquals(claim,esperado)||
            System.Diagnostics.Stopwatch.GetElapsedTime(inicio)>TimeSpan.FromSeconds(30))
            throw new InvalidOperationException("Consulta cliente Production nao autoriza novo envio.");
        claim.Consumir();
    }
}
internal sealed class AsaasProductionClienteStore(Func<Context> contexto,AsaasProductionRuntimeScope scope,IConfiguration config)
{
    private AsaasProductionCheckoutAuthority Autoridade=>scope.Autoridade??
        throw new InvalidOperationException("Cadastro de cliente exige autoridade de checkout.");
    private async Task<(string Nome,string Cpf)> Origem(Context ctx,CancellationToken ct)
    {
        string nome,cpf;
        if(Autoridade.Adesao is Guid id)
        {
            var p=await ctx.IntencoesVenda.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id,ct);
            if(p is null||p.Status!=StatusIntencaoVenda.AguardandoPagamento)
                throw new InvalidOperationException("Pedido nao permite cadastro Production.");
            nome=p.Nome;cpf=p.Cpf;
        }
        else if(Autoridade.Titular is Guid titular)
        {
            var p=await ctx.Beneficiarios.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==titular,ct);
            if(p is null||p.TipoPessoa!=TipoPessoa.Fisica) throw new InvalidOperationException("Titular Production invalido.");
            nome=p.Nome;cpf=p.Cpf;
        }
        else throw new InvalidOperationException("Origem do cliente Production invalida.");
        nome=nome.Trim(); cpf=new(cpf.Where(char.IsAsciiDigit).ToArray());
        if(nome.Length is <1 or >150||nome.Any(char.IsControl)||!AsaasCheckoutPublicoService.CpfValido(cpf))
            throw new InvalidOperationException("Dados cadastrais invalidos.");
        return(nome,cpf);
    }
    private Task<AsaasClienteVinculo?> Buscar(Context ctx,CancellationToken ct,bool rastrear=false)
    {
        IQueryable<AsaasClienteVinculo> query=rastrear?ctx.AsaasClientes:ctx.AsaasClientes.AsNoTracking();
        return Autoridade.Adesao is Guid adesao?query.SingleOrDefaultAsync(x=>x.IntencaoVendaId==adesao,ct):
            query.SingleOrDefaultAsync(x=>x.BeneficiarioId==Autoridade.Titular,ct);
    }
    private AsaasProductionClienteClaim Snapshot(AsaasClienteVinculo c,(string Nome,string Cpf) p,bool primeira=false)
    {
        c.ExigirAmbiente(AsaasEnvironmentPolicy.Production);
        if(c.Id==Guid.Empty||c.BeneficiarioId!=Autoridade.Titular||c.IntencaoVendaId!=Autoridade.Adesao)
            throw new InvalidOperationException("Vinculo cliente Production fora da origem.");
        return new(c.Id,c.IntencaoVendaId,c.BeneficiarioId,p.Nome,p.Cpf,c.TentativaCriacaoEmUtc,primeira,c.ClienteAsaasId);
    }
    internal async Task<AsaasProductionClienteClaim> PrepararAsync(CancellationToken ct)
    {
        if(scope.Capacidade!="Emission")throw new InvalidOperationException("Capacidade de emissao obrigatoria.");
        await using var ctx=contexto();await using var tx=await scope.AbrirAsync(ctx,config,ct);
        var p=await Origem(ctx,ct);
        var c=await Buscar(ctx,ct,true);
        if(c is null)
        {
            c=AsaasClienteVinculo.CriarParaAmbiente("Production",Autoridade.Titular,Autoridade.Adesao);
            ctx.AsaasClientes.Add(c);
        }
        _=Snapshot(c,p);
        bool primeira=c.ClienteAsaasId is null&&!c.TentativaCriacaoEmUtc.HasValue;
        if(primeira)c.PrepararCriacao();
        await ctx.SaveChangesAsync(ct);
        var result=Snapshot(c,p,primeira);
        await scope.RevalidarAutoridadeAsync(ctx,config,ct);await tx.CommitAsync(ct);
        return result;
    }
    internal async Task<AsaasProductionClienteClaim> RevalidarAsync(AsaasProductionClienteClaim esperado,CancellationToken ct)
    {
        await using var ctx=contexto();await using var tx=await scope.AbrirAsync(ctx,config,ct);
        var c=await Buscar(ctx,ct)??throw new InvalidOperationException("Vinculo cliente inexistente.");
        var atual=Snapshot(c,await Origem(ctx,ct));
        if(!esperado.Mesmo(atual))throw new InvalidOperationException("Cliente Production alterado.");
        await scope.RevalidarAutoridadeAsync(ctx,config,ct);await tx.CommitAsync(ct);
        return atual;
    }
    internal async Task VincularAsync(AsaasProductionClienteClaim esperado,AsaasClienteResumo resultado,CancellationToken ct)
    {
        await using var ctx=contexto();await using var tx=await scope.AbrirAsync(ctx,config,ct);
        var c=await Buscar(ctx,ct,true)??throw new InvalidOperationException("Vinculo cliente inexistente.");
        var atual=Snapshot(c,await Origem(ctx,ct));
        if(!esperado.Mesmo(atual)||esperado.Tentativa is null||resultado.ReferenciaExterna!=esperado.Referencia||
            (c.ClienteAsaasId is not null&&c.ClienteAsaasId!=resultado.Id)||
            await ctx.AsaasClientes.AnyAsync(x=>x.Id!=c.Id&&x.ClienteAsaasId==resultado.Id,ct))
            throw new InvalidOperationException("Vinculacao cliente Production divergente.");
        if(c.ClienteAsaasId is null){c.VincularCliente(resultado.Id);await ctx.SaveChangesAsync(ct);}
        await scope.RevalidarAutoridadeAsync(ctx,config,ct);await tx.CommitAsync(ct);
    }
}