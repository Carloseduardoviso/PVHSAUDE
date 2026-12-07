using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;
using PVHSAUDE.Application.ViewModels;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Net.Http.Headers;
internal static class FinanceiroLoginHttpTests
{
 public static async Task Run()
 {
  const string banco="PVHSAUDE_Homologacao_0404_20261203";
  var options=new DbContextOptionsBuilder<Context>().UseSqlServer(@"Server=(localdb)\MSSQLLocalDB;Database="+banco+";Integrated Security=True;TrustServerCertificate=True").Options;
  var account=new PVHSAUDE.Infra.Auth.Account(new Infra.Auth.ProfileManager(new System.Security.Claims.ClaimsPrincipal()),new PVHSAUDE.Infra.Auth.Access(new Microsoft.AspNetCore.Http.HttpContextAccessor(),new HttpClient(),Microsoft.Extensions.Options.Options.Create(new PVHSAUDE.Infra.Helper.Settings.ApisSetting{SsaUrlApi="http://127.0.0.1:15041"})));
  await using var db=new Context(options,account);
  await db.Database.OpenConnectionAsync();
  if(db.Database.GetDbConnection().Database!=banco) throw new Exception("Banco incorreto");
  var senha=Guid.NewGuid().ToString("N");
  var email=Guid.NewGuid().ToString("N")+"@example.test";
  var u=new Usuario{NomeCompleto="Teste Financeiro HTTP",Email=email,EmailNormalizado=email.ToUpperInvariant(),Role=Role.Administrador,Ativo=true,MenusPermitidos=MenusAdministrativos.Gravar(new[]{"Financeiro"})};
  u.SenhaHash=new PasswordHasher<Usuario>().HashPassword(u,senha);
  db.Set<Usuario>().Add(u);
  await db.SaveChangesAsync();
  try {
   using var h=new HttpClient{BaseAddress=new Uri("http://127.0.0.1:15041/")};
   using var login=await h.PostAsJsonAsync("Auth/login",new{Email=email,Senha=senha});
   if(login.StatusCode!=HttpStatusCode.OK)throw new Exception("Login HTTP "+login.StatusCode);
   Console.WriteLine("PASS login administrativo HTTP 200");
   using var json=JsonDocument.Parse(await login.Content.ReadAsStringAsync());
   h.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",json.RootElement.GetProperty("token").GetString());
   using var sessao=await h.GetAsync("Auth/sessao");
   if(sessao.StatusCode!=HttpStatusCode.OK)throw new Exception("Sessao HTTP "+sessao.StatusCode);
   Console.WriteLine("PASS sessao JWT HTTP 200");
   using var invalido=await h.GetAsync("api/financeiro/contratos");
   if(invalido.StatusCode!=HttpStatusCode.BadRequest)throw new Exception("Parametro obrigatorio nao validado");
   Console.WriteLine("PASS contratos sem beneficiario HTTP 400");
   using var contratos=await h.GetAsync("api/financeiro/contratos?beneficiarioId="+Guid.NewGuid());
   if(contratos.StatusCode!=HttpStatusCode.OK)throw new Exception("Contratos HTTP "+contratos.StatusCode);
   Console.WriteLine("PASS contratos autenticados HTTP 200");
   var dia=DateTime.UtcNow.AddHours(-4).Date;
   var indicadoresRota=$"api/financeiro/indicadores?inicio={dia:yyyy-MM-dd}&fim={dia.AddMonths(2):yyyy-MM-dd}";
   async Task<PVHSAUDE.Application.AppService.IndicadoresFinanceirosVm> Indicadores(){
    using var r=await h.GetAsync(indicadoresRota);
    if(r.StatusCode!=HttpStatusCode.OK)throw new Exception("Indicadores HTTP "+r.StatusCode);
    return await r.Content.ReadFromJsonAsync<PVHSAUDE.Application.AppService.IndicadoresFinanceirosVm>() ?? throw new Exception("Indicadores vazios");
   }
   var antes=await Indicadores();
   var numero="TEST-"+Guid.NewGuid().ToString("N");
   var plano=new Plano(numero,null,100m,Periodicidade.Mensal,null);
   var cpf=Random.Shared.NextInt64(10000000000L,99999999999L).ToString();
   var b=new Beneficiario(numero,cpf,new DateTime(1990,1,1),plano.Id,dia,dia.AddYears(1));
   db.AddRange(plano,b);
   await db.SaveChangesAsync();
   var payload=new{Numero=numero,BeneficiarioId=b.Id,DataContratacao=dia,PrimeiroVencimento=dia};
   using var criado=await h.PostAsJsonAsync("api/financeiro/contratos",payload);
   if(criado.StatusCode!=HttpStatusCode.OK)throw new Exception("Criacao contrato HTTP "+criado.StatusCode);
   using var resposta=JsonDocument.Parse(await criado.Content.ReadAsStringAsync());
   var id=resposta.RootElement.GetProperty("id").GetGuid();
   Console.WriteLine("PASS criacao contrato HTTP 200");
   using var duplicado=await h.PostAsJsonAsync("api/financeiro/contratos",payload);
   if(duplicado.StatusCode!=HttpStatusCode.Conflict)throw new Exception("Duplicado HTTP "+duplicado.StatusCode);
   Console.WriteLine("PASS contrato duplicado HTTP 409");
   var salvo=await db.Contratos.AsNoTracking().SingleAsync(x=>x.Id==id);
   if(salvo.BeneficiarioId!=b.Id || salvo.Valor!=100m || salvo.Numero!=numero)throw new Exception("Persistencia incorreta");
   Console.WriteLine("PASS contrato persistido SQL Server");
   using var obtido=await h.GetAsync("api/financeiro/contratos/"+id);
   if(obtido.StatusCode!=HttpStatusCode.OK)throw new Exception("Consulta contrato HTTP "+obtido.StatusCode);
   Console.WriteLine("PASS consulta contrato criado HTTP 200");
   var rota=$"api/financeiro/contratos/{id}/mensalidades";
   using var parcela=await h.PostAsJsonAsync(rota,new{NumeroParcela=1});
   if(parcela.StatusCode!=HttpStatusCode.OK)throw new Exception("Parcela HTTP "+parcela.StatusCode);
   using var parcelaJson=JsonDocument.Parse(await parcela.Content.ReadAsStringAsync());
   var mensalidadeId=parcelaJson.RootElement.GetProperty("id").GetGuid();
   Console.WriteLine("PASS mensalidade individual HTTP 200");
   using var repetida=await h.PostAsJsonAsync(rota,new{NumeroParcela=1});
   if(repetida.StatusCode!=HttpStatusCode.Conflict)throw new Exception("Parcela duplicada HTTP "+repetida.StatusCode);
   Console.WriteLine("PASS mensalidade duplicada HTTP 409");
   async Task<int> Lote(){
    using var r=await h.PostAsJsonAsync(rota+"/lote",new{Limite=dia.AddMonths(2)});
    if(r.StatusCode!=HttpStatusCode.OK)throw new Exception("Lote HTTP "+r.StatusCode);
    using var j=JsonDocument.Parse(await r.Content.ReadAsStringAsync());
    return j.RootElement.GetProperty("quantidade").GetInt32();
   }
   if(await Lote()!=2)throw new Exception("Quantidade lote incorreta");
   Console.WriteLine("PASS lote gerou duas mensalidades");
   if(await Lote()!=0)throw new Exception("Lote repetido duplicou mensalidades");
   Console.WriteLine("PASS lote repetido sem duplicacao");
   var parcelas=await db.Mensalidades.AsNoTracking().Where(x=>x.ContratoId==id).OrderBy(x=>x.NumeroParcela).ToListAsync();
   if(parcelas.Count!=3 || parcelas[0].Id!=mensalidadeId)throw new Exception("Quantidade persistida incorreta");
   for(int i=0;i<3;i++){
    var venc=dia.AddMonths(i);
    if(parcelas[i].NumeroParcela!=i+1 || parcelas[i].Valor!=100m || parcelas[i].DataVencimento!=venc || parcelas[i].Competencia!=new DateTime(venc.Year,venc.Month,1))throw new Exception("Dados parcela incorretos");
   }
   Console.WriteLine("PASS tres mensalidades persistidas com valores vencimentos e competencias corretos");
   var pagamentoRota=$"{rota}/{mensalidadeId}/pagamentos";
   var solicitacao=Guid.NewGuid();
   var parcial=new{SolicitacaoId=solicitacao,Valor=60m,DataPagamento=dia,FormaPagamento="PIX"};
   using var pg=await h.PostAsJsonAsync(pagamentoRota,parcial);
   if(pg.StatusCode!=HttpStatusCode.OK)throw new Exception("Pagamento parcial HTTP "+pg.StatusCode);
   using var pgJson=JsonDocument.Parse(await pg.Content.ReadAsStringAsync());
   var pagamentoId=pgJson.RootElement.GetProperty("id").GetGuid();
   Console.WriteLine("PASS pagamento parcial HTTP 200");
   using var retry=await h.PostAsJsonAsync(pagamentoRota,parcial);
   if(retry.StatusCode!=HttpStatusCode.OK)throw new Exception("Retry HTTP "+retry.StatusCode);
   using var retryJson=JsonDocument.Parse(await retry.Content.ReadAsStringAsync());
   if(retryJson.RootElement.GetProperty("id").GetGuid()!=pagamentoId)throw new Exception("Retry criou outro pagamento");
   Console.WriteLine("PASS pagamento idempotente");
   var baixas=await db.Pagamentos.AsNoTracking().Where(x=>x.MensalidadeId==mensalidadeId).ToListAsync();
   if(baixas.Count!=1 || baixas[0].Valor!=60m || baixas[0].RegistradoPorId!=u.Id || parcelas[0].Valor-baixas.Sum(x=>x.Valor)!=40m)throw new Exception("Saldo ou auditoria incorretos");
   Console.WriteLine("PASS pagamento persistido 60 saldo 40 usuario correto");
   using var excesso=await h.PostAsJsonAsync(pagamentoRota,new{SolicitacaoId=Guid.NewGuid(),Valor=41m,DataPagamento=dia,FormaPagamento="PIX"});
   if(excesso.IsSuccessStatusCode)throw new Exception("Pagamento acima do saldo aceito");
   if(excesso.StatusCode!=HttpStatusCode.BadRequest && excesso.StatusCode!=HttpStatusCode.Conflict)throw new Exception("Excesso HTTP "+excesso.StatusCode);
   Console.WriteLine("PASS pagamento acima do saldo rejeitado");
   using var integral=await h.PostAsJsonAsync(pagamentoRota,new{SolicitacaoId=Guid.NewGuid(),Valor=40m,DataPagamento=dia,FormaPagamento="PIX"});
   if(integral.StatusCode!=HttpStatusCode.OK)throw new Exception("Quitacao HTTP "+integral.StatusCode);
   using var integralJson=JsonDocument.Parse(await integral.Content.ReadAsStringAsync());
   var segundoPagamentoId=integralJson.RootElement.GetProperty("id").GetGuid();
   Console.WriteLine("PASS quitacao HTTP 200");
   var quitados=await db.Pagamentos.AsNoTracking().Where(x=>x.MensalidadeId==mensalidadeId).ToListAsync();
   if(quitados.Count!=2 || quitados.Sum(x=>x.Valor)!=100m || !quitados.Any(x=>x.Id==segundoPagamentoId))throw new Exception("Quitacao persistida incorreta");
   Console.WriteLine("PASS dois pagamentos persistidos saldo zero");
   using var extra=await h.PostAsJsonAsync(pagamentoRota,new{SolicitacaoId=Guid.NewGuid(),Valor=1m,DataPagamento=dia,FormaPagamento="PIX"});
   if(extra.StatusCode!=HttpStatusCode.BadRequest && extra.StatusCode!=HttpStatusCode.Conflict)throw new Exception("Pagamento apos quitacao HTTP "+extra.StatusCode);
   Console.WriteLine("PASS pagamento apos quitacao rejeitado");
   if(await db.Pagamentos.CountAsync(x=>x.MensalidadeId==mensalidadeId)!=2)throw new Exception("Pagamento indevido persistido");
   Console.WriteLine("PASS nenhuma baixa excedente persistida");
   var estornoRota=$"{pagamentoRota}/{segundoPagamentoId}/estorno";
   var motivo="Estorno ficticio homologacao";
   using var estorno=await h.PostAsJsonAsync(estornoRota,new{Motivo=motivo});
   if(estorno.StatusCode!=HttpStatusCode.NoContent)throw new Exception("Estorno HTTP "+estorno.StatusCode);
   Console.WriteLine("PASS estorno HTTP 204");
   var aposEstorno=await db.Pagamentos.AsNoTracking().Where(x=>x.MensalidadeId==mensalidadeId).ToListAsync();
   var estornado=aposEstorno.Single(x=>x.Id==segundoPagamentoId);
   if(aposEstorno.Count!=2 || estornado.Valor!=40m || estornado.EstornadoEmUtc==null || estornado.EstornadoPorId!=u.Id || estornado.MotivoEstorno!=motivo)throw new Exception("Auditoria estorno incorreta");
   Console.WriteLine("PASS estorno preservou registro e auditoria");
   if(parcelas[0].Valor-aposEstorno.Where(x=>x.EstornadoEmUtc==null).Sum(x=>x.Valor)!=40m)throw new Exception("Saldo apos estorno incorreto");
   Console.WriteLine("PASS saldo reaberto 40");
   using var estornoRepetido=await h.PostAsJsonAsync(estornoRota,new{Motivo=motivo});
   if(estornoRepetido.StatusCode!=HttpStatusCode.Conflict && estornoRepetido.StatusCode!=HttpStatusCode.BadRequest)throw new Exception("Estorno repetido HTTP "+estornoRepetido.StatusCode);
   Console.WriteLine("PASS estorno duplicado rejeitado");
   var finalEstorno=await db.Pagamentos.AsNoTracking().SingleAsync(x=>x.Id==segundoPagamentoId);
   if(finalEstorno.EstornadoEmUtc!=estornado.EstornadoEmUtc || finalEstorno.MotivoEstorno!=motivo)throw new Exception("Auditoria alterada");
   Console.WriteLine("PASS auditoria original preservada");
   var cancelRota=$"{rota}/{mensalidadeId}/cancelamento";
   var motivoCancel="Cancelamento ficticio homologacao";
   using var bloqueado=await h.PostAsJsonAsync(cancelRota,new{Motivo=motivoCancel});
   if(bloqueado.StatusCode!=HttpStatusCode.Conflict && bloqueado.StatusCode!=HttpStatusCode.BadRequest)throw new Exception("Cancelamento com pagamento HTTP "+bloqueado.StatusCode);
   Console.WriteLine("PASS cancelamento com pagamento ativo rejeitado");
   using var estornoRestante=await h.PostAsJsonAsync($"{pagamentoRota}/{pagamentoId}/estorno",new{Motivo=motivo});
   if(estornoRestante.StatusCode!=HttpStatusCode.NoContent)throw new Exception("Estorno restante HTTP "+estornoRestante.StatusCode);
   using var cancelado=await h.PostAsJsonAsync(cancelRota,new{Motivo=motivoCancel});
   if(cancelado.StatusCode!=HttpStatusCode.NoContent)throw new Exception("Cancelamento HTTP "+cancelado.StatusCode);
   Console.WriteLine("PASS cancelamento HTTP 204");
   var cobranca=await db.Mensalidades.AsNoTracking().SingleAsync(x=>x.Id==mensalidadeId);
   if(cobranca.DataCancelamento==null || cobranca.CanceladoEmUtc==null || cobranca.CanceladoPorId!=u.Id || cobranca.MotivoCancelamento!=motivoCancel)throw new Exception("Auditoria cancelamento incorreta");
   Console.WriteLine("PASS auditoria cancelamento persistida");
   using var novoPg=await h.PostAsJsonAsync(pagamentoRota,new{SolicitacaoId=Guid.NewGuid(),Valor=1m,DataPagamento=dia,FormaPagamento="PIX"});
   if(novoPg.StatusCode!=HttpStatusCode.Conflict && novoPg.StatusCode!=HttpStatusCode.BadRequest)throw new Exception("Pagamento cancelado HTTP "+novoPg.StatusCode);
   Console.WriteLine("PASS pagamento em cobranca cancelada rejeitado");
   using var novoCancel=await h.PostAsJsonAsync(cancelRota,new{Motivo="Outro motivo"});
   if(novoCancel.StatusCode!=HttpStatusCode.Conflict && novoCancel.StatusCode!=HttpStatusCode.BadRequest)throw new Exception("Cancelamento repetido HTTP "+novoCancel.StatusCode);
   var preservada=await db.Mensalidades.AsNoTracking().SingleAsync(x=>x.Id==mensalidadeId);
   var historico=await db.Pagamentos.AsNoTracking().Where(x=>x.MensalidadeId==mensalidadeId).ToListAsync();
   if(preservada.CanceladoEmUtc!=cobranca.CanceladoEmUtc || preservada.MotivoCancelamento!=motivoCancel || historico.Count!=2 || historico.Any(x=>x.EstornadoEmUtc==null))throw new Exception("Historico cancelamento incorreto");
   Console.WriteLine("PASS cancelamento duplicado rejeitado e historico preservado");
   var depois=await Indicadores();
   if(depois.ValorCobrancas-antes.ValorCobrancas!=200m || depois.Recebido!=antes.Recebido || depois.Saldo-antes.Saldo!=200m || depois.SaldoVencido!=antes.SaldoVencido)throw new Exception("Totais indicadores incorretos");
   Console.WriteLine("PASS indicadores HTTP totais e saldo corretos");
   if(depois.CobrancasCanceladas-antes.CobrancasCanceladas!=1 || depois.PagamentosEstornados-antes.PagamentosEstornados!=2)throw new Exception("Contagem auditoria incorreta");
   Console.WriteLine("PASS indicadores cancelamentos e estornos corretos");
   if(depois.BeneficiariosComCobrancas-antes.BeneficiariosComCobrancas!=1 || depois.BeneficiariosInadimplentes!=antes.BeneficiariosInadimplentes || depois.TaxaInadimplencia!=decimal.Round(100m*depois.BeneficiariosInadimplentes/depois.BeneficiariosComCobrancas,2))throw new Exception("Indicadores beneficiarios incorretos");
   Console.WriteLine("PASS indicadores beneficiarios distintos e taxa correta");
   using var filtroInvalido=await h.GetAsync($"api/financeiro/indicadores?inicio={dia:yyyy-MM-dd}&fim={dia.AddDays(-1):yyyy-MM-dd}");
   if(filtroInvalido.StatusCode!=HttpStatusCode.BadRequest)throw new Exception("Filtro indicadores HTTP "+filtroInvalido.StatusCode);
   Console.WriteLine("PASS indicadores filtro invalido rejeitado");
   var vencimento=dia.AddDays(-2);
   using var contratoVencido=await h.PostAsJsonAsync("api/financeiro/contratos",new{Numero=numero+"-V",BeneficiarioId=b.Id,DataContratacao=vencimento,PrimeiroVencimento=vencimento});
   if(contratoVencido.StatusCode!=HttpStatusCode.OK)throw new Exception("Contrato vencido HTTP "+contratoVencido.StatusCode);
   using var cv=JsonDocument.Parse(await contratoVencido.Content.ReadAsStringAsync());
   var rv=$"api/financeiro/contratos/{cv.RootElement.GetProperty("id").GetGuid()}/mensalidades";
   using var mv=await h.PostAsJsonAsync(rv,new{NumeroParcela=1});
   if(mv.StatusCode!=HttpStatusCode.OK)throw new Exception("Mensalidade vencida HTTP "+mv.StatusCode);
   using var mvid=JsonDocument.Parse(await mv.Content.ReadAsStringAsync());
   var rp=$"{rv}/{mvid.RootElement.GetProperty("id").GetGuid()}/pagamentos";
   async Task ConferirPendencia(decimal saldo){
    using var r=await h.GetAsync("api/financeiro/inadimplencia?beneficiarioId="+b.Id);
    if(r.StatusCode!=HttpStatusCode.OK)throw new Exception("Inadimplencia HTTP "+r.StatusCode);
    var lista=await r.Content.ReadFromJsonAsync<PVHSAUDE.Application.AppService.BeneficiarioInadimplenciaVm[]>() ?? throw new Exception("Lista nula");
    if(saldo==0){if(lista.Length!=0)throw new Exception("Pendencia indevida");return;}
    if(lista.Length!=1 || lista[0].BeneficiarioId!=b.Id || lista[0].SaldoVencido!=saldo || lista[0].QuantidadeVencidas!=1 || lista[0].MaiorAtrasoDias!=2)throw new Exception("Pendencia incorreta");
   }
   async Task<Guid> Baixar(decimal valor){
    using var r=await h.PostAsJsonAsync(rp,new{SolicitacaoId=Guid.NewGuid(),Valor=valor,DataPagamento=dia,FormaPagamento="PIX"});
    if(r.StatusCode!=HttpStatusCode.OK)throw new Exception("Baixa vencida HTTP "+r.StatusCode);
    using var j=JsonDocument.Parse(await r.Content.ReadAsStringAsync());
    return j.RootElement.GetProperty("id").GetGuid();
   }
   b.DefinirStatus(StatusBeneficiario.Ativo);
   var estabelecimento=new Credenciado(numero,numero,Random.Shared.NextInt64(10000000000000L,99999999999999L).ToString(),null,null,null,null,null,null,null,null,TipoCredenciado.Clinica,StatusCredenciamento.Ativo);
   var ub=new Usuario{NomeCompleto=numero,Email=numero+"-b@example.test",EmailNormalizado=(numero+"-b@example.test").ToUpperInvariant(),Role=Role.Beneficiario,Ativo=true,CpfSolicitado=cpf,BeneficiarioId=b.Id};
   var uc=new Usuario{NomeCompleto=numero,Email=numero+"-c@example.test",EmailNormalizado=(numero+"-c@example.test").ToUpperInvariant(),Role=Role.Credenciado,Ativo=true};
   uc.VincularCredenciado(estabelecimento.Id);
   ub.SenhaHash=new PasswordHasher<Usuario>().HashPassword(ub,senha);
   uc.SenhaHash=new PasswordHasher<Usuario>().HashPassword(uc,senha);
   db.AddRange(estabelecimento,ub,uc);
   await db.SaveChangesAsync();
   try {
   using var hb=new HttpClient{BaseAddress=h.BaseAddress};
   using var hc=new HttpClient{BaseAddress=h.BaseAddress};
   async Task Autenticar(HttpClient cliente,string caminho,object dados){
    using var r=await cliente.PostAsJsonAsync(caminho,dados);
    if(r.StatusCode!=HttpStatusCode.OK)throw new Exception("Login portal HTTP "+r.StatusCode);
    using var j=JsonDocument.Parse(await r.Content.ReadAsStringAsync());
    cliente.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",j.RootElement.GetProperty("token").GetString());
   }
   await Autenticar(hb,"Auth/beneficiario",new{Cpf=cpf,Senha=senha});
   await Autenticar(hc,"api/portal-credenciado/login",new{Email=uc.Email,Senha=senha});
   string? tokenCarteira=null;
   async Task ConferirArea(bool apta){
    using var me=await hb.GetAsync("api/acesso-beneficiario/me");
    var area=await me.Content.ReadFromJsonAsync<PVHSAUDE.Application.ViewModels.AreaBeneficiarioVm>();
    if(me.StatusCode!=HttpStatusCode.OK || area?.AptaAtendimento!=apta)throw new Exception("Situacao area divergente");
    using var qr=await hb.GetAsync("api/acesso-beneficiario/carteirinha/token");
    if(qr.StatusCode!=(apta?HttpStatusCode.OK:HttpStatusCode.Forbidden))throw new Exception("Emissao QR divergente");
    if(apta){using var qj=JsonDocument.Parse(await qr.Content.ReadAsStringAsync());tokenCarteira=qj.RootElement.GetProperty("token").GetString();}
    Console.WriteLine("PASS area e emissao QR "+apta);
   }
   async Task ConferirCarteira(string esperado){
    using var r=await hc.PostAsJsonAsync("api/portal-credenciado/validar",new{Token=tokenCarteira});
    if(r.StatusCode!=HttpStatusCode.OK)throw new Exception("Validacao carteira HTTP "+r.StatusCode);
    using var j=JsonDocument.Parse(await r.Content.ReadAsStringAsync());
    if(j.RootElement.GetProperty("resultado").GetString()!=esperado)throw new Exception("Elegibilidade incorreta: "+esperado);
    Console.WriteLine("PASS portal credenciado "+esperado);
   }
   await ConferirPendencia(100m);
   await ConferirArea(false);
   Console.WriteLine("PASS inadimplencia HTTP saldo 100");
   await Baixar(60m);
   await ConferirPendencia(40m);
   await ConferirArea(false);
   Console.WriteLine("PASS inadimplencia parcial saldo 40");
   var ultimaBaixa=await Baixar(40m);
   await ConferirPendencia(0m);
   await ConferirArea(true); await ConferirCarteira("APTO");
   Console.WriteLine("PASS inadimplencia regularizada");
   using var reabertura=await h.PostAsJsonAsync($"{rp}/{ultimaBaixa}/estorno",new{Motivo=motivo});
   if(reabertura.StatusCode!=HttpStatusCode.NoContent)throw new Exception("Estorno vencida HTTP "+reabertura.StatusCode);
   await ConferirPendencia(40m);
   await ConferirArea(false);
   await ConferirCarteira("INAPTO"); Console.WriteLine("PASS inadimplencia restabelecida apos estorno");
   var concorrentes=await Task.WhenAll(h.PostAsJsonAsync(rota,new{NumeroParcela=4}),h.PostAsJsonAsync(rota,new{NumeroParcela=4}));
   try {
    if(concorrentes.Count(x=>x.StatusCode==HttpStatusCode.OK)!=1 || concorrentes.Count(x=>x.StatusCode==HttpStatusCode.Conflict)!=1)throw new Exception("Geracao concorrente incorreta");
    if(await db.Mensalidades.CountAsync(x=>x.ContratoId==id && x.NumeroParcela==4)!=1)throw new Exception("Parcela concorrente duplicada");
    Console.WriteLine("PASS geracao concorrente sem duplicidade");
   } finally {foreach(var r in concorrentes)r.Dispose();}
   var alvo=parcelas[1].Id;
   var rotaConc=$"{rota}/{alvo}/pagamentos";
   var mesmoPedido=new{SolicitacaoId=Guid.NewGuid(),Valor=60m,DataPagamento=dia,FormaPagamento="PIX"};
   var retries=await Task.WhenAll(h.PostAsJsonAsync(rotaConc,mesmoPedido),h.PostAsJsonAsync(rotaConc,mesmoPedido));
   try {
    if(retries.Any(x=>x.StatusCode!=HttpStatusCode.OK))throw new Exception("Retry concorrente falhou");
    using var j1=JsonDocument.Parse(await retries[0].Content.ReadAsStringAsync());
    using var j2=JsonDocument.Parse(await retries[1].Content.ReadAsStringAsync());
    if(j1.RootElement.GetProperty("id").GetGuid()!=j2.RootElement.GetProperty("id").GetGuid() || await db.Pagamentos.CountAsync(x=>x.MensalidadeId==alvo)!=1)throw new Exception("Retry concorrente duplicado");
    Console.WriteLine("PASS pagamento concorrente idempotente");
   } finally {foreach(var r in retries)r.Dispose();}
   var disputa=await Task.WhenAll(h.PostAsJsonAsync(rotaConc,new{SolicitacaoId=Guid.NewGuid(),Valor=40m,DataPagamento=dia,FormaPagamento="PIX"}),h.PostAsJsonAsync(rotaConc,new{SolicitacaoId=Guid.NewGuid(),Valor=40m,DataPagamento=dia,FormaPagamento="PIX"}));
   try {
    if(disputa.Count(x=>x.StatusCode==HttpStatusCode.OK)!=1 || disputa.Count(x=>x.StatusCode==HttpStatusCode.Conflict || x.StatusCode==HttpStatusCode.BadRequest)!=1)throw new Exception("Disputa saldo incorreta");
    var registros=await db.Pagamentos.AsNoTracking().Where(x=>x.MensalidadeId==alvo).ToListAsync();
    if(registros.Count!=2 || registros.Sum(x=>x.Valor)!=100m)throw new Exception("Saldo concorrente incorreto");
    Console.WriteLine("PASS pagamentos concorrentes respeitam saldo");
   using var webHandler=new HttpClientHandler{AllowAutoRedirect=false,ServerCertificateCustomValidationCallback=(request,cert,chain,errors)=>request.RequestUri?.IsLoopback==true};
   using var webClient=new HttpClient(webHandler){BaseAddress=new Uri("https://localhost:15042/")};
   using var anonWeb=await webClient.GetAsync("Administracao/Financeiro");
   if(anonWeb.StatusCode!=HttpStatusCode.Redirect)throw new Exception("Painel anonimo HTTP "+anonWeb.StatusCode);
   using var loginWeb=await webClient.GetAsync("Conta/Login");
   var htmlLogin=await loginWeb.Content.ReadAsStringAsync();
   var antiforgery=System.Text.RegularExpressions.Regex.Match(htmlLogin,"name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
   if(loginWeb.StatusCode!=HttpStatusCode.OK || string.IsNullOrEmpty(antiforgery))throw new Exception("Formulario login web invalido");
   using var entrar=await webClient.PostAsync("Conta/Login",new FormUrlEncodedContent(new Dictionary<string,string>{{"Email",email},{"Senha",senha},{"__RequestVerificationToken",antiforgery}}));
   if(entrar.StatusCode!=HttpStatusCode.Redirect)throw new Exception("Login web HTTP "+entrar.StatusCode);
   Console.WriteLine("PASS login administrativo web e antiforgery");
   using var painel=await webClient.GetAsync($"Administracao/Financeiro?inicio={dia:yyyy-MM-dd}&fim={dia.AddMonths(3):yyyy-MM-dd}");
   var htmlPainel=await painel.Content.ReadAsStringAsync();
   if(painel.StatusCode!=HttpStatusCode.OK || !htmlPainel.Contains("Taxa de inadimplencia") || !htmlPainel.Contains("Exportar CSV") || htmlPainel.Contains("Nao foi possivel carregar os dados financeiros"))throw new Exception("Painel web nao renderizado");
   Console.WriteLine("PASS painel financeiro Razor com API real");
   using var listaWeb=await webClient.GetAsync($"Administracao/Financeiro/Mensalidades?inicio={dia:yyyy-MM-dd}&fim={dia.AddMonths(3):yyyy-MM-dd}&beneficiarioId={b.Id}");
   var htmlLista=await listaWeb.Content.ReadAsStringAsync();
   if(listaWeb.StatusCode!=HttpStatusCode.OK || !htmlLista.Contains(numero) || !htmlLista.Contains("Registrar pagamento"))throw new Exception("Lista web nao renderizada");
   Console.WriteLine("PASS mensalidades Razor com dados reais");
   using var csvWeb=await webClient.GetAsync("Administracao/Financeiro/ExportarInadimplencia");
   if(csvWeb.StatusCode!=HttpStatusCode.OK || csvWeb.Content.Headers.ContentType?.MediaType!="text/csv")throw new Exception("CSV web invalido");
   Console.WriteLine("PASS exportacao CSV web");
   async Task<string> FormToken(HttpClient client,string path){
    using var r=await client.GetAsync(path);
    var html=await r.Content.ReadAsStringAsync();
    var t=System.Text.RegularExpressions.Regex.Match(html,"name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
    if(r.StatusCode!=HttpStatusCode.OK || string.IsNullOrEmpty(t))throw new Exception("Formulario portal invalido "+path);
    return t;
   }
   using var bh=new HttpClientHandler{AllowAutoRedirect=false,ServerCertificateCustomValidationCallback=(request,cert,chain,errors)=>request.RequestUri?.IsLoopback==true};
   using var ch=new HttpClientHandler{AllowAutoRedirect=false,ServerCertificateCustomValidationCallback=(request,cert,chain,errors)=>request.RequestUri?.IsLoopback==true};
   using var bw=new HttpClient(bh){BaseAddress=webClient.BaseAddress};
   using var cw=new HttpClient(ch){BaseAddress=webClient.BaseAddress};
   // Preserve the production rate limit; wait for a new window before portal login.
   await Task.Delay(TimeSpan.FromSeconds(61));
   var cadastro="Beneficiario/BeneficiarioConta/Cadastro?ativar=true";
   var novaSenha=Guid.NewGuid().ToString("N");
   async Task<HttpResponseMessage> Ativar(string credencial,string nova) =>
    await bw.PostAsync(cadastro,new FormUrlEncodedContent(new Dictionary<string,string>{{"Cpf",cpf},{"CredencialTemporaria",credencial},{"Senha",nova},{"ConfirmarSenha",nova},{"__RequestVerificationToken",await FormToken(bw,cadastro)}}));
   using(var paginaCadastro=await bw.GetAsync(cadastro))
   {
    var htmlCadastro=await paginaCadastro.Content.ReadAsStringAsync();
    if(paginaCadastro.StatusCode!=HttpStatusCode.OK || !htmlCadastro.Contains("CredencialTemporaria") || !htmlCadastro.Contains("ConfirmarSenha"))
     throw new Exception("Formulario de primeiro acesso invalido");
   }
   using(var invalida=await Ativar(Guid.NewGuid().ToString("N"),novaSenha))
    if(invalida.StatusCode!=HttpStatusCode.OK)throw new Exception("Credencial invalida nao rejeitada");
   using(var ativada=await Ativar(senha,novaSenha))
    if(ativada.StatusCode!=HttpStatusCode.Redirect || !(ativada.Headers.Location?.ToString().Contains("Login")==true))
     throw new Exception("Ativacao nao redirecionou ao login");
   using(var credencialReutilizada=await Ativar(senha,Guid.NewGuid().ToString("N")))
    if(credencialReutilizada.StatusCode!=HttpStatusCode.OK)throw new Exception("Credencial anterior reutilizada");
   Console.WriteLine("PASS cadastro web com credencial invalida, ativacao sem email e bloqueio de reutilizacao");
   await Task.Delay(TimeSpan.FromSeconds(61));
   var bl="Beneficiario/BeneficiarioConta/Login";
   var cl="Credenciado/Portal/Login";
   using var br=await bw.PostAsync(bl,new FormUrlEncodedContent(new Dictionary<string,string>{{"Cpf",cpf},{"Senha",novaSenha},{"__RequestVerificationToken",await FormToken(bw,bl)}}));
   if(br.StatusCode!=HttpStatusCode.Redirect)throw new Exception("Login beneficiario web "+br.StatusCode);
   using var area=await bw.GetAsync("Beneficiario/MinhaArea");
   if(area.StatusCode!=HttpStatusCode.OK || !(await area.Content.ReadAsStringAsync()).Contains(numero))throw new Exception("Area beneficiario web invalida");
   Console.WriteLine("PASS beneficiario web login e area privada");
   foreach(var pagina in new[]{"Dados","Plano","Pagamentos","Dependentes","Carteirinha","AlterarSenha"})
   {
    using var respostaPagina=await bw.GetAsync("Beneficiario/MinhaArea/"+pagina);
    var htmlPagina=await respostaPagina.Content.ReadAsStringAsync();
    if(respostaPagina.StatusCode!=HttpStatusCode.OK || !htmlPagina.Contains("</html>",StringComparison.OrdinalIgnoreCase))
     throw new Exception("Pagina beneficiario "+pagina+" HTTP "+respostaPagina.StatusCode);
    Console.WriteLine("PASS pagina autenticada beneficiario "+pagina);
   }
   using var selecao=await h.GetAsync("api/financeiro/beneficiarios/selecao");
   if(selecao.StatusCode!=HttpStatusCode.OK)throw new Exception("Selecao financeira "+selecao.StatusCode);
   using var jsonSelecao=System.Text.Json.JsonDocument.Parse(await selecao.Content.ReadAsStringAsync());
   if(jsonSelecao.RootElement.GetArrayLength()==0 || jsonSelecao.RootElement.EnumerateArray().Any(x=>x.EnumerateObject().Count()!=2 || !x.TryGetProperty("id",out _) || !x.TryGetProperty("nome",out _)))throw new Exception("Selecao financeira expos dados indevidos");
   using var cadastroRestrito=await h.GetAsync("api/beneficiarios");
   if(cadastroRestrito.StatusCode!=HttpStatusCode.Forbidden)throw new Exception("Cadastro integral liberado indevidamente");
   Console.WriteLine("PASS selecao financeira minima sem liberar cadastro");
   using var contratosWeb=await webClient.GetAsync("Administracao/Financeiro/Contratos");
   if(contratosWeb.StatusCode!=HttpStatusCode.OK)throw new Exception("Contratos web "+contratosWeb.StatusCode);
   Console.WriteLine("PASS pagina autenticada contratos");
   using var cr=await cw.PostAsync(cl,new FormUrlEncodedContent(new Dictionary<string,string>{{"Email",uc.Email},{"Senha",senha},{"__RequestVerificationToken",await FormToken(cw,cl)}}));
   if(cr.StatusCode!=HttpStatusCode.Redirect)throw new Exception("Login credenciado web "+cr.StatusCode);
   var ctWeb=await FormToken(cw,"Credenciado/Portal");
   using var validacaoWeb=await cw.PostAsync("Credenciado/Portal/Validar",new FormUrlEncodedContent(new Dictionary<string,string>{{"token",tokenCarteira!},{"__RequestVerificationToken",ctWeb}}));
   if(validacaoWeb.StatusCode!=HttpStatusCode.OK || !(await validacaoWeb.Content.ReadAsStringAsync()).Contains("<strong>INAPTO</strong>"))throw new Exception("Validacao credenciado web invalida");
   Console.WriteLine("PASS credenciado web login e validacao INAPTO");
   if(!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PVHSAUDE_VISUAL_SCRIPT")))
   {
    var script=Environment.GetEnvironmentVariable("PVHSAUDE_VISUAL_SCRIPT")!;
    var dir=Environment.GetEnvironmentVariable("PVHSAUDE_VISUAL_DIR")!;
    var vis=new System.Diagnostics.ProcessStartInfo("node") { UseShellExecute=false, RedirectStandardOutput=true, RedirectStandardError=true };
    vis.ArgumentList.Add(script);
    vis.ArgumentList.Add(dir);
    vis.Environment["VIS_ADMIN_EMAIL"]=email;
    vis.Environment["VIS_BEN_CPF"]=cpf;
    vis.Environment["VIS_CRED_EMAIL"]=uc.Email;
    vis.Environment["VIS_PASS"]=senha;
    vis.Environment["VIS_BEN_ID"]=b.Id.ToString();
    vis.Environment["VIS_CONTRACT_ID"]=id.ToString();
    vis.Environment["VIS_MONTHLY_ID"]=mensalidadeId.ToString();
    vis.Environment["VIS_BEN_NAME"]=numero;
    using var visual=System.Diagnostics.Process.Start(vis) ?? throw new Exception("Edge visual nao iniciou");
    var visualOut=visual.StandardOutput.ReadToEndAsync();
    var visualErr=visual.StandardError.ReadToEndAsync();
    Console.WriteLine(await visualOut);
    await visual.WaitForExitAsync();
    if(visual.ExitCode!=0)throw new Exception("Homologacao visual falhou: "+await visualErr);
    Console.WriteLine("PASS Edge CDP visual autenticado");
   }
   using var negado=await bw.GetAsync("Administracao/Financeiro");
   if(negado.StatusCode!=HttpStatusCode.Redirect)throw new Exception("Isolamento beneficiario web falhou");
   Console.WriteLine("PASS isolamento administrativo web");
   var contaRota="api/acesso-beneficiario/contas/"+ub.Id;
   using var proibido=await hb.PostAsync(contaRota+"/bloquear",null);
   if(proibido.StatusCode!=HttpStatusCode.Unauthorized)throw new Exception("Bloqueio indevido");
   Console.WriteLine("PASS beneficiario nao bloqueia contas");
   using var bloqueio=await h.PostAsync(contaRota+"/bloquear",null);
   if(bloqueio.StatusCode!=HttpStatusCode.NoContent)throw new Exception("Bloqueio administrativo "+bloqueio.StatusCode);
   using var revogado=await hb.GetAsync("api/acesso-beneficiario/sessao");
   if(revogado.StatusCode!=HttpStatusCode.Unauthorized)throw new Exception("JWT nao revogado");
   using var webRevogado=await bw.GetAsync("Beneficiario/MinhaArea");
   if(webRevogado.StatusCode!=HttpStatusCode.Redirect)throw new Exception("Cookie nao revogado");
   Console.WriteLine("PASS bloqueio revoga JWT e cookie");
   using var loginBloqueado=await hb.PostAsJsonAsync("Auth/beneficiario",new{Cpf=cpf,Senha=novaSenha});
   if(loginBloqueado.StatusCode!=HttpStatusCode.Unauthorized)throw new Exception("Login bloqueado aceito");
   Console.WriteLine("PASS login bloqueado rejeitado");
   using var reativado=await h.PostAsync(contaRota+"/reativar",null);
   if(reativado.StatusCode!=HttpStatusCode.NoContent)throw new Exception("Reativacao "+reativado.StatusCode);
   using var antigo=await hb.GetAsync("api/acesso-beneficiario/sessao");
   if(antigo.StatusCode!=HttpStatusCode.Unauthorized)throw new Exception("JWT antigo aceito");
   await Autenticar(hb,"Auth/beneficiario",new{Cpf=cpf,Senha=novaSenha});
   using var novo=await hb.GetAsync("api/acesso-beneficiario/sessao");
   if(novo.StatusCode!=HttpStatusCode.OK)throw new Exception("Nova sessao rejeitada");
   Console.WriteLine("PASS reativacao exige novo JWT");
   } finally {foreach(var r in disputa)r.Dispose();}
   } finally { ub.Ativo=false; uc.Ativo=false; await db.SaveChangesAsync(); }
  } finally {
   u.Ativo=false;
   await db.SaveChangesAsync();
  }
 }
}
