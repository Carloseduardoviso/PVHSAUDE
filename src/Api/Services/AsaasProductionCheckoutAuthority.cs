using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using PVHSAUDE.Domain.Enuns;
using PVHSAUDE.Domain.Entities;

namespace PVHSAUDE.Api.Services;

/// <summary>Autorizacao vinculada a origem, nunca recebida como DTO. Token bruto nao
/// armazenado; revalida token/hash/expiracao ou usuario ativo/familia em cada transacao.</summary>
internal sealed class AsaasProductionCheckoutAuthority
{
    internal Guid? Adesao {get;}
    internal Guid? Mensalidade {get;}
    internal Guid? Titular {get;}
    private readonly Guid? acesso,usuario;
    private readonly string? hash;
    private readonly DateTime? expira;
    private AsaasProductionCheckoutAuthority(Guid? adesao,Guid? mensalidade,Guid? titular,Guid? acesso,Guid? usuario,string? hash,DateTime? expira)
    {this.Adesao=adesao;this.Mensalidade=mensalidade;this.Titular=titular;this.acesso=acesso;this.usuario=usuario;this.hash=hash;this.expira=expira;}

    internal static async Task<AsaasProductionCheckoutAuthority?> PublicaAsync(Context db,string hash,CancellationToken ct)
    {
        var a=await db.AcessosPublicosIntencao.AsNoTracking().SingleOrDefaultAsync(x=>x.TokenHash==hash,ct);
        if(a is null||a.TokenHash!=hash||a.ExpiraEmUtc<=DateTime.UtcNow) return null;
        return new(a.IntencaoVendaId,null,null,a.Id,null,hash,a.ExpiraEmUtc);
    }
    internal static async Task<AsaasProductionCheckoutAuthority?> FamiliarAsync(Context db,Guid user,Guid mensalidade,CancellationToken ct)
    {
        if(user==Guid.Empty||mensalidade==Guid.Empty)return null;
        var pessoa=await db.Set<Usuario>().AsNoTracking().SingleOrDefaultAsync(x=>x.Id==user&&x.Ativo&&x.Role==Role.Beneficiario,ct);
        if(pessoa?.BeneficiarioId is not Guid titular)return null;
        var area=await new FinanceiroBeneficiarioConsultaService(db).ConsultarAsync(user,ct);
        if(area is null||!area.Mensalidades.Any(x=>x.Id==mensalidade))return null;
        return new(null,mensalidade,titular,null,user,null,null);
    }
    internal async Task ValidarAsync(Context db,CancellationToken ct)
    {
        if(acesso.HasValue)
        {
            var a=await db.AcessosPublicosIntencao.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==acesso,ct);
            if(a is null||a.TokenHash!=hash||a.IntencaoVendaId!=Adesao||a.ExpiraEmUtc!=expira||a.ExpiraEmUtc<=DateTime.UtcNow)
                throw new InvalidOperationException("Acesso checkout expirado ou divergente.");
        }
        else
        {
            if(usuario is not Guid user||Mensalidade is not Guid mensal||Titular is not Guid titular)
                throw new InvalidOperationException("Autorizacao checkout invalida.");
            var atual=await FamiliarAsync(db,user,mensal,ct);
            if(atual?.Titular!=titular) throw new InvalidOperationException("Autorizacao familiar alterada.");
        }
    }
}