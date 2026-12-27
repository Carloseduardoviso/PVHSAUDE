using System.Net;
using System.Text;
using System.Text.Json;
using Infra.Data.Base;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Controllers;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;
using PVHSAUDE.Domain.Services;

internal static class AsaasProductionRuntimeServiceTests
{
    public static async Task Run()
    {
        void Check(bool ok,string label)
        { if(!ok) throw new Exception("FAIL: "+label); Console.WriteLine("PASS: "+label); }
        var name="PVHSAUDE_AsaasProductionTeste_"+Guid.NewGuid().ToString("N");
        var options=new DbContextOptionsBuilder<Context>().UseSqlServer(
            "Server=(localdb)\\MSSQLLocalDB;Database="+name+";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
        var dbId=Guid.NewGuid(); var conta=Guid.NewGuid();
        Context Open()=>new(options,null!);
        await using var fixture=Open();
        var cfg=AsaasProductionEmissaoEnsaioTests.Config(dbId,conta,optIn:false);
        cfg["Asaas:Production:RuntimeValidationEnabled"]="true";
        cfg["Asaas:Production:RemoteAccountId"]="account_synthetic";
        cfg["Asaas:Production:DatabaseServer"]=@"(localdb)\MSSQLLocalDB";
        cfg["Asaas:Production:DatabaseName"]=name;
        string pagamento="pay_synthetic";
        var req=Guid.NewGuid(); var remote=new Remote(req,"cus_synthetic",pagamento);
        var plano=new Plano("Plano ficticio",null,89.90m,Periodicidade.Mensal,null);
        var adesao=new IntencaoVenda("Sintetico","sintetico@example.invalid","","00000000000",plano.Id,plano.Nome,89.90m,0,"","");
        var vinculo=AsaasClienteVinculo.CriarParaAmbiente("Production",null,adesao.Id);
        vinculo.VincularCliente(remote.Customer);
                Task<int> Count(string table)=>table switch
        {
            "AsaasProductionEvento"=>fixture.AsaasProductionEventos.CountAsync(),
            "AsaasProductionFila"=>fixture.AsaasProductionFilas.CountAsync(),
            "AsaasProductionDecisao"=>fixture.AsaasProductionDecisoes.CountAsync(),
            "AsaasProductionLedger"=>fixture.AsaasProductionLedgers.CountAsync(),
            _=>throw new ArgumentException("Fixture table fora da lista.")
        };
        string Body(string id,string tipo="PAYMENT_RECEIVED")=>JsonSerializer.Serialize(new { id, @event=tipo,payment=new {id=pagamento}});
        HttpRequest Request(string json,string token=AsaasProductionWebhookEnsaioTests.Token)
        {
            var request=new DefaultHttpContext().Request; request.Method="POST"; request.ContentType="application/json";
            request.Headers["asaas-access-token"]=token; request.Body=new MemoryStream(Encoding.UTF8.GetBytes(json)); request.ContentLength=request.Body.Length;
            return request;
        }
        try
        {
            // No-GO controller: neither context nor handler is opened.
            var disabled=new AsaasProductionRuntimeService(new ConfigurationBuilder().Build(),options,null!);
            var controller=new AsaasProductionWebhookController(disabled) { ControllerContext=new ControllerContext {HttpContext=new DefaultHttpContext()} };
            var response=await controller.Receber(default);
            Check(response is StatusCodeResult {StatusCode:503},"Rota Production default-off");
            await fixture.Database.MigrateAsync();
            await fixture.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO dbo.AsaasAmbienteBanco (Id,AmbienteAsaas,DatabaseIdentity,ContaAsaasIdentidade) VALUES (1,{"Production"},{dbId},{conta})");
            fixture.AddRange(plano,adesao,vinculo); await fixture.SaveChangesAsync();
            var service=AsaasProductionRuntimeService.CriarValidacao(cfg,Open,()=>new Handler(remote));
            var result=await service.EmitirAdesaoAsync(req,adesao.Id,89.90m,new DateTime(2027,1,15),"PIX",default);
            Check(result.PagamentoId==pagamento && result.Estado=="Criada" && remote.Posts==1,"Runtime reserva/ticket/POST/vinculo Production");
            var replay=await service.EmitirAdesaoAsync(req,adesao.Id,89.90m,new DateTime(2027,1,15),"PIX",default);
            Check(replay.PagamentoId==pagamento && remote.Posts==1,"Replay persistido nao reenvia");
            Check(await service.ReceberAsync(Request(Body("evt_runtime"),"wrong"),default)==401,"Webhook Production token invalido");
            Check(await Count("AsaasProductionEvento")==0,"Token invalido sem recibo");
            Check(await service.ReceberAsync(Request(Body("evt_runtime")),default)==200 &&
                await Count("AsaasProductionEvento")==1 && await Count("AsaasProductionFila")==1,"HTTP 200 somente apos recibo e fila duraveis");
            Check(await service.ReceberAsync(Request(Body("evt_runtime")),default)==200 &&
                await Count("AsaasProductionEvento")==1 && await Count("AsaasProductionFila")==1,"Reentrega idempotente");
            Check(await service.ReceberAsync(Request(Body("evt_runtime","PAYMENT_CONFIRMED")),default)==409,"Mesmo ID com payload diferente bloqueado");
            async Task<StatusIntencaoVenda> EstadoAdesao()=>await fixture.IntencoesVenda.AsNoTracking().Where(x=>x.Id==adesao.Id).Select(x=>x.Status).SingleAsync();
            async Task<AsaasBaixaFinanceira> BaixaAdesao()=>await fixture.AsaasBaixas.AsNoTracking().SingleAsync(x=>x.IntencaoVendaId==adesao.Id);
            remote.Status="RECEIVED";
            await fixture.Database.ExecuteSqlRawAsync("""
                CREATE TRIGGER dbo.TrgProductionTesteFalhaConclusao ON dbo.AsaasProductionFila
                AFTER UPDATE AS BEGIN SET NOCOUNT ON; IF EXISTS(SELECT 1 FROM inserted WHERE Estado='Concluido')
                THROW 51133,'Falha sintetica de conclusao',1; END;
                """);
            try
            {
                Check(await service.ProcessarUmAsync(default)==AsaasProductionWorkerResultado.Incerto &&
                    await Count("AsaasProductionDecisao")==1 && await Count("AsaasProductionLedger")==0 &&
                    !await fixture.AsaasBaixas.AnyAsync() && await EstadoAdesao()==StatusIntencaoVenda.AguardandoPagamento,
                    "Rollback atomico se conclusao da fila falhar apos efeito financeiro");
            }
            finally { await fixture.Database.ExecuteSqlRawAsync("DROP TRIGGER dbo.TrgProductionTesteFalhaConclusao;"); }
            await fixture.Database.ExecuteSqlRawAsync("UPDATE dbo.AsaasProductionFila SET LeaseAteUtc=DATEADD(second,-1,SYSUTCDATETIME()) WHERE EventoId='evt_runtime' AND Estado='Reservado'");
            Check(await service.ProcessarUmAsync(default)==AsaasProductionWorkerResultado.Concluido &&
                await Count("AsaasProductionDecisao")==1 && await Count("AsaasProductionLedger")==1 &&
                (await BaixaAdesao()).AmbienteAsaas=="Production" && await EstadoAdesao()==StatusIntencaoVenda.PagamentoEfetuado,
                "Recovery novo lease mesma decisao conclui baixa integral e adesao");
            var primeira=await BaixaAdesao();
            Check(await service.ReceberAsync(Request(Body("evt_replay","PAYMENT_CONFIRMED")),default)==200 &&
                await service.ProcessarUmAsync(default)==AsaasProductionWorkerResultado.Concluido &&
                await Count("AsaasProductionLedger")==1 && (await BaixaAdesao()).Id==primeira.Id &&
                (await BaixaAdesao()).EventoConfirmacaoId=="evt_runtime","Confirmacao distinta idempotente");
            remote.Status="REFUND_REQUESTED";
            Check(await service.ReceberAsync(Request(Body("evt_pendente","PAYMENT_REFUND_IN_PROGRESS")),default)==200 &&
                await service.ProcessarUmAsync(default)==AsaasProductionWorkerResultado.Pendente &&
                (await BaixaAdesao()).EstornadoEmUtc is null,"Pedido de estorno nao conclui nem baixa saldo");
            remote.Status="REFUNDED";
            foreach(var refund in new object?[]{null,new[]{new {id="ref_partial",status="DONE",value=10m}},
                new[]{new {id="ref_pending",status="PENDING",value=89.90m}},
                new[]{new {id="ref_over",status="DONE",value=90m}},
                new[]{new {id="ref_same",status="DONE",value=44.95m},new {id="ref_same",status="DONE",value=44.95m}}})
            {
                remote.Refunds=refund; var id="evt_invalido_"+Guid.NewGuid().ToString("N");
                Check(await service.ReceberAsync(Request(Body(id,"PAYMENT_REFUNDED")),default)==200 &&
                    await service.ProcessarUmAsync(default)==AsaasProductionWorkerResultado.Incerto &&
                    (await BaixaAdesao()).EstornadoEmUtc is null && await Count("AsaasProductionLedger")==1,
                    "Estorno sem prova integral DONE rejeitado");
            }
            remote.Refunds=new[]{new {id="ref_done_a",status="DONE",value=40m},new {id="ref_done_b",status="DONE",value=49.90m},
                new {id="ref_cancelled",status="CANCELLED",value=20m}};
            Check(await service.ReceberAsync(Request(Body("evt_refund","PAYMENT_REFUNDED")),default)==200 &&
                await service.ProcessarUmAsync(default)==AsaasProductionWorkerResultado.Concluido &&
                await Count("AsaasProductionLedger")==2 && (await BaixaAdesao()).EstornadoEmUtc is not null &&
                await EstadoAdesao()==StatusIntencaoVenda.AguardandoPagamento,"Estorno total soma DONE, preserva historico e reabre adesao");
            Check(await service.ReceberAsync(Request(Body("evt_refund_replay","PAYMENT_REFUNDED")),default)==200 &&
                await service.ProcessarUmAsync(default)==AsaasProductionWorkerResultado.Concluido &&
                await Count("AsaasProductionLedger")==2 && (await BaixaAdesao()).EventoEstornoId=="evt_refund",
                "Estorno distinto idempotente");
            remote.Status="RECEIVED"; remote.Refunds=null;
            Check(await service.ReceberAsync(Request(Body("evt_tardio")),default)==200 &&
                await service.ProcessarUmAsync(default)==AsaasProductionWorkerResultado.Incerto &&
                await EstadoAdesao()==StatusIntencaoVenda.AguardandoPagamento,"Confirmacao tardia nao reabre baixa estornada");

            var titular=new Beneficiario("Titular sintetico","00000000001",new DateTime(1980,1,1),
                plano.Id,new DateTime(2027,1,1),new DateTime(2028,1,1));
            titular.DefinirCodigo("TM001/2027");
            var contrato=new Contrato("TEST-MENS-01",titular.Id,plano.Id,100m,Periodicidade.Mensal,new DateTime(2027,1,1),new DateTime(2027,1,15));
            var mensalidade=new Mensalidade(contrato,1);
            var novoCliente=AsaasClienteVinculo.CriarParaAmbiente("Production",titular.Id,null);
            novoCliente.VincularCliente("cus_mensal");
            fixture.AddRange(titular,contrato,mensalidade,novoCliente); await fixture.SaveChangesAsync();
            var reqMens=Guid.NewGuid(); pagamento="pay_mensal";
            remote=new Remote(reqMens,"cus_mensal",pagamento,100m);
            Check((await service.EmitirMensalidadeAsync(reqMens,mensalidade.Id,titular.Id,100m,mensalidade.DataVencimento,"PIX",default)).Estado=="Criada",
                "Runtime mensalidade titular vinculado");
            async Task<decimal> Saldo()
            {
                var m=await fixture.Mensalidades.AsNoTracking().SingleAsync(x=>x.Id==mensalidade.Id);
                var baixas=await fixture.AsaasBaixas.AsNoTracking().Where(x=>x.MensalidadeId==m.Id).ToListAsync();
                return RegraFinanceira.Avaliar(m,Array.Empty<Pagamento>(),DateTime.UtcNow.Date,baixas).Saldo;
            }
            remote.Status="RECEIVED";
            Check(await service.ReceberAsync(Request(Body("evt_mens_baixa")),default)==200 &&
                await service.ProcessarUmAsync(default)==AsaasProductionWorkerResultado.Concluido && await Saldo()==0,
                "Baixa Production mensalidade quita saldo pela regra financeira existente");
            remote.Status="REFUNDED"; remote.Refunds=new[]{new {id="ref_mens",status="DONE",value=100m}};
            Check(await service.ReceberAsync(Request(Body("evt_mens_estorno","PAYMENT_REFUNDED")),default)==200 &&
                await service.ProcessarUmAsync(default)==AsaasProductionWorkerResultado.Concluido && await Saldo()==100m,
                "Estorno Production mensalidade reabre saldo");
            Check(await fixture.AsaasBaixas.CountAsync()==2 && await Count("AsaasProductionLedger")==4 &&
                !await fixture.Pagamentos.AnyAsync(),"Duas baixas e dois estornos em ledger, sem pagamento manual duplicado");
            cfg["Asaas:Production:RuntimeValidationEnabled"]="false";
            var eventos=await Count("AsaasProductionEvento");
            Check(await service.ReceberAsync(Request(Body("evt_disabled")),default)==503 &&
                await Count("AsaasProductionEvento")==eventos,"Desabilitar scope bloqueia recepcao");
        }
        finally { await fixture.Database.EnsureDeletedAsync(); }
    }

    private sealed class Remote(Guid reserva,string customer,string pagamento,decimal valor=89.90m)
    {
        public string Customer=>customer;
        public int Posts; public int EventGets;
        public string Status="PENDING"; public string? DueDate;
        public object? Refunds;
        public string Account=>"""{"id":"account_synthetic","commercialInfo":"APPROVED","bankAccountInfo":"APPROVED","documentation":"APPROVED","general":"APPROVED"}""";
        public string Payment()=>JsonSerializer.Serialize(new {id=pagamento,externalReference="pvh-"+reserva.ToString("N"),
            customer,billingType="PIX",value=valor,dueDate=DueDate,refunds=Refunds,deleted=false,status=Status,invoiceUrl="https://www.asaas.com/i/fatura-ficticia"});
    }
    private sealed class Handler(Remote remote):HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if(request.RequestUri?.Host!="api.asaas.com" || request.RequestUri.Scheme!="https" ||
                !request.Headers.TryGetValues("access_token",out var keys) || keys.Single()!="$aact_prod_PVHSAUDE_HTTP_TESTE_NAO_SECRET")
                throw new Exception("FAIL: HTTP scope ficticio");
            var path=request.RequestUri.AbsolutePath;
            string json;
            if(request.Method==HttpMethod.Get && path=="/v3/myAccount/status/") json=remote.Account;
            else if(request.Method==HttpMethod.Get && path=="/v3/payments")
                json="""{"object":"list","hasMore":false,"limit":2,"offset":0,"totalCount":0,"data":[]}""";
            else if(request.Method==HttpMethod.Post && path=="/v3/payments") {using var doc=JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct)); remote.DueDate=doc.RootElement.GetProperty("dueDate").GetString(); remote.Posts++; json=remote.Payment();}
            else if(request.Method==HttpMethod.Get && path.StartsWith("/v3/payments/pay_",StringComparison.Ordinal))
            {remote.EventGets++;json=remote.Payment();}
            else throw new Exception("FAIL: metodo ou rota inesperado");
            return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(json,Encoding.UTF8,"application/json")};
        }
    }
}