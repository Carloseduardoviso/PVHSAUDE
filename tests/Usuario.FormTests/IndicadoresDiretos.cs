using System.Linq.Expressions;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;
using PVHSAUDE.Domain.Interfaces.Repository;
using PVHSAUDE.Application.AppService;
public static class IndicadoresDiretos {
 public static async Task Run(){
 var d=new DateTime(2026,1,1); var u=Guid.NewGuid();
 var c=new Contrato("A",Guid.NewGuid(),Guid.NewGuid(),100,Periodicidade.Mensal,d,d);
 var c2=new Contrato("B",Guid.NewGuid(),Guid.NewGuid(),100,Periodicidade.Mensal,d,d);
 var a=new Mensalidade(c,1);var b=new Mensalidade(c,2);var z=new Mensalidade(c2,1);
 var p=new Pagamento(z,100,d,"PIX",u,new DateTimeOffset(d,TimeSpan.Zero));
 var svc=new IndicadoresFinanceirosService(new Repo<Mensalidade>([a,b,z]),new Repo<Pagamento>([p]));
 var r=await svc.ConsultarAsync(d,d.AddMonths(2),d.AddMonths(2),default);
 if(r.ValorCobrancas!=300 || r.Recebido!=100 || r.Saldo!=200 || r.SaldoVencido!=200 || r.BeneficiariosComCobrancas!=2 || r.BeneficiariosInadimplentes!=1 || r.TaxaInadimplencia!=50) throw new Exception("Indicadores diretos divergentes");
 Console.WriteLine("PASS Indicadores diretos: totais, titulares distintos e taxa 50%");
 var vazio=await svc.ConsultarAsync(d.AddYears(1),d.AddYears(1),d.AddYears(1),default);
 if(vazio.ValorCobrancas!=0 || vazio.TaxaInadimplencia!=0 || vazio.BeneficiariosComCobrancas!=0)throw new Exception("Indicadores vazios");
 Console.WriteLine("PASS Indicadores diretos: periodo vazio");
 }
 private sealed class Repo<T>(List<T> itens):IEntityRepository<T> where T:class {
 public Task<List<T>> ListarAsync(Expression<Func<T,bool>>? filtro,CancellationToken ct,params Expression<Func<T,object>>[] includes)=>Task.FromResult(filtro==null?itens.ToList():itens.Where(filtro.Compile()).ToList());
 public Task<T?> ObterAsync(Expression<Func<T,bool>> filtro,CancellationToken ct,params Expression<Func<T,object>>[] includes)=>Task.FromResult(itens.SingleOrDefault(filtro.Compile()));
 public Task<bool> ExisteAsync(Expression<Func<T,bool>> filtro,CancellationToken ct)=>Task.FromResult(itens.Any(filtro.Compile()));
 public void Adicionar(T entidade)=>throw new NotSupportedException();
 public void Remover(T entidade)=>throw new NotSupportedException();
 }
}
