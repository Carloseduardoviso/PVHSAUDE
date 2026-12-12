using System.Net;
using System.Text;
using System.Text.Json;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class AsaasParcelasVencimentosSqlTests
{
    private static int checks;
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception("FAIL: "+message);
        checks++;Console.WriteLine("PASS: "+message);
    }
    private static async Task Reject(Func<Task> act, string message)
    {
        try { await act(); }
        catch (InvalidOperationException) { Check(true,message); return; }
        throw new Exception("FAIL: "+message);
    }

    public static async Task Run()
    {
        var dbName="PVH_AsaasVencimentos_"+Guid.NewGuid().ToString("N")[..8];
        var options=new DbContextOptionsBuilder<Context>().UseSqlServer(
            "Server=(localdb)\\MSSQLLocalDB;Database="+dbName+
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
        var cfg=new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string,string?> {
                ["Asaas:Enabled"]="true",
                ["Asaas:Environment"]="Sandbox",
                ["Asaas:ApiKey"]="$aact_hmlg_CHAVE_FICTICIA_SEM_ACESSO",
                ["Asaas:Parcelamento:DueDateReviewSandboxEnabled"]="false",
                ["Asaas:Parcelamento:EligibilityPreviewSandboxEnabled"]="true",
                ["Asaas:Parcelamento:CardRiskPreviewSandboxEnabled"]="true"
            }).Build();
        await using var db=new Context(options,null!);
        try
        {
            await db.Database.MigrateAsync();
            var plano=new Plano("Plano vencimentos",null,100m,Periodicidade.Mensal,null);
            var adesao=new IntencaoVenda("Conferencia vencimentos",
                "vencimentos@example.invalid","69999999999","52998224725",
                plano.Id,plano.Nome,plano.Valor,0,"Endereco teste","");
            var cliente=new AsaasClienteVinculo(null,adesao.Id);
            cliente.VincularCliente("cus_vencimento");
            db.AddRange(plano,adesao,cliente);
            await db.SaveChangesAsync();
            var vinculo=new AsaasCobrancaVinculo(adesao.Id,null,adesao.Id,100m,
                DateTime.UtcNow.Date.AddDays(5),"CREDIT_CARD");
            vinculo.ConfigurarParcelamento(3,100m,100m,"v1");
            vinculo.MarcarResultadoIncerto();
            vinculo.VincularCobranca("pay_due_1");
            vinculo.VincularParcelamentoAsaas("ins_due");
            db.AsaasCobrancas.Add(vinculo);
            await db.SaveChangesAsync();
            await new AsaasParcelasControleService(db).RegistrarGrupoConferidoAsync(
                vinculo.Id, [
                    new("pay_due_1",1,33.33m),
                    new("pay_due_2",2,33.33m),
                    new("pay_due_3",3,33.34m)
                ],default);
            var mock=new MockDue(vinculo.ReferenciaExterna);
            using var http=new HttpClient(mock);
            var consulta=new AsaasParcelasVencimentosService(db,
                new AsaasSandboxOperacoesClient(http,cfg),cfg);
            var risco=new AsaasParcelasRiscoCarteirinhaService(db,cfg,
                new AsaasParcelasElegibilidadeService(db,cfg));
            Check(!consulta.Habilitado,"Opt-in de vencimento desativado por padrao.");
            await Reject(()=>consulta.ConferirAsync(vinculo.Id,default),
                "Conferencia sem flag e rejeitada antes do GET.");
            Check(mock.Gets==0,"Flag desativada nao consulta a API.");
            cfg["Asaas:Parcelamento:DueDateReviewSandboxEnabled"]="true";
            Check(consulta.Habilitado,"Habilitada apenas por flag Sandbox dedicada.");
            var anterior=await risco.AvaliarAsync(vinculo.Id,default);
            Check(!anterior.AtrasoComprovado &&
                anterior.Classificacao=="ParcelasPendentesSemProvaDeAtraso",
                "Antes dos GETs nenhuma inadimplencia pode ser inferida.");
            mock.CorromperValorNumero=2;
            await Reject(()=>consulta.ConferirAsync(vinculo.Id,default),
                "Divergencia do valor da segunda parcela bloqueia lote inteiro.");
            Check(await db.AsaasParcelas.AsNoTracking()
                .CountAsync(x=>x.VencimentoConferido.HasValue)==0,
                "Falha no segundo GET nao grava a primeira parcela.");
            mock.CorromperValorNumero=null;
            mock.DataInvalidaNumero=3;
            await Reject(()=>consulta.ConferirAsync(vinculo.Id,default),
                "Data invalida da terceira parcela e rejeitada.");
            Check(await db.AsaasParcelas.AsNoTracking()
                .CountAsync(x=>x.VencimentoConferido.HasValue)==0,
                "Falha da ultima parcela mantem lote sem snapshots.");
            mock.DataInvalidaNumero=null;
            mock.ClienteInvalidoNumero=2;
            await Reject(()=>consulta.ConferirAsync(vinculo.Id,default),
                "Identidade de cliente divergente invalida lote.");
            mock.ClienteInvalidoNumero=null;
            var conferido=await consulta.ConferirAsync(vinculo.Id,default);
            Check(conferido.ParcelasConferidas==3 && conferido.ComStatusVencido==1 &&
                mock.Posts==0 && mock.Gets==10,
                "GET autenticado confere tres parcelas e registra um OVERDUE real.");
            var parcelas=await db.AsaasParcelas.AsNoTracking()
                .Where(x=>x.AsaasCobrancaVinculoId==vinculo.Id)
                .OrderBy(x=>x.Numero).ToListAsync();
            Check(parcelas.Count==3 &&
                parcelas[0].VencimentoConferido==DateTime.UtcNow.Date.AddDays(-10) &&
                parcelas[1].VencimentoConferido==DateTime.UtcNow.Date.AddDays(20) &&
                parcelas[2].VencimentoConferido==DateTime.UtcNow.Date.AddDays(50) &&
                parcelas.All(x=>x.ConferidoEmUtc.HasValue),
                "Datas distintas de cada parcela persistidas no SQL sem inferencia por grupo.");
            var avaliado=await risco.AvaliarAsync(vinculo.Id,default);
            Check(avaliado.AtrasoComprovado && avaliado.ParcelasComAtrasoConferido==1 &&
                avaliado.Classificacao=="AtrasoConferidoSobRevisao" &&
                !avaliado.SuspensaoAutomaticaAutorizada,
                "Risco distingue atraso comprovado sem suspender a carteirinha.");
            var repetido=await consulta.ConferirAsync(vinculo.Id,default);
            Check(repetido.ParcelasConferidas==3 &&
                await db.AsaasParcelas.CountAsync()==3,
                "Reconsulta idempotente nao duplica o ledger.");
            mock.StatusVencido=false;
            var regularizado=await consulta.ConferirAsync(vinculo.Id,default);
            Check(regularizado.ComStatusVencido==0 &&
                !(await risco.AvaliarAsync(vinculo.Id,default)).AtrasoComprovado,
                "Novo status PENDING desfaz sinalizacao de atraso anterior.");
            mock.AlterarVencimentoNumero=2;
            await Reject(()=>consulta.ConferirAsync(vinculo.Id,default),
                "Mudanca de vencimento historico exige revisao, nao sobrescrita.");
            mock.AlterarVencimentoNumero=null;
            mock.OnGet = n => {
                if (n != 2) return;
                var local = db.AsaasParcelas.Single(x => x.Numero == 2);
                local.RegistrarVencimentoConferido(
                    DateTime.UtcNow.Date.AddDays(20), "PENDING");
                db.SaveChanges();
            };
            await Reject(() => consulta.ConferirAsync(vinculo.Id, default),
                "Conferencia concorrente mais recente nao pode ser sobrescrita.");
            mock.OnGet = null;
            Check((await db.AsaasParcelas.AsNoTracking()
                    .SingleAsync(x=>x.Numero==2)).VencimentoConferido ==
                    DateTime.UtcNow.Date.AddDays(20),
                "Vencimento previamente conferido preservado apos divergencia.");
            Check(await db.AsaasBaixas.CountAsync()==0 &&
                (await db.IntencoesVenda.AsNoTracking().SingleAsync()).Status==
                    StatusIntencaoVenda.AguardandoPagamento && mock.Posts==0,
                "Nenhuma baixa, cobranca, suspensao ou POST remoto executado.");
            cfg["Asaas:Environment"]="Production";
            var gets=mock.Gets;
            Check(!consulta.Habilitado,"Production desliga conferencia de vencimentos.");
            await Reject(()=>consulta.ConferirAsync(vinculo.Id,default),
                "Production nao acessa o ledger Sandbox.");
            Check(mock.Gets==gets,"Bloqueio de Production anterior ao GET.");
            Console.WriteLine($"Vencimentos Asaas SQL: {checks} verificacoes.");
        }
        finally {await db.Database.EnsureDeletedAsync();}
    }

    private sealed class MockDue(string referencia) : HttpMessageHandler
    {
        public int Gets {get;private set;}
        public int Posts {get;private set;}
        public int? CorromperValorNumero {get;set;}
        public int? DataInvalidaNumero {get;set;}
        public int? ClienteInvalidoNumero {get;set;}
        public int? AlterarVencimentoNumero {get;set;}
        public bool StatusVencido {get;set;}=true;
        public Action<int>? OnGet {get;set;}

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage req,CancellationToken ct)
        {
            if(req.Method!=HttpMethod.Get)
            {
                Posts++;
                throw new InvalidOperationException("HTTP escrito nao permitido.");
            }
            Gets++;
            var id=req.RequestUri!.AbsolutePath.Split('/').Last();
            if(!id.StartsWith("pay_due_",StringComparison.Ordinal) ||
                !int.TryParse(id["pay_due_".Length..],out var n) || n is < 1 or > 3)
                throw new InvalidOperationException("Pagamento nao esperado.");
            var due=DateTime.UtcNow.Date.AddDays(-10+(n-1)*30);
            if(AlterarVencimentoNumero==n) due=due.AddDays(1);
            OnGet?.Invoke(n);
            var json=new
            {
                id,installment="ins_due",installmentNumber=n,
                customer=ClienteInvalidoNumero==n?"cus_invalido":"cus_vencimento",
                billingType="CREDIT_CARD",externalReference=referencia,
                value=CorromperValorNumero==n?99m:n==3?33.34m:33.33m,
                dueDate=DataInvalidaNumero==n?"data-invalida":due.ToString("yyyy-MM-dd"),
                status=n==1&&StatusVencido?"OVERDUE":"PENDING"
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){
                Content=new StringContent(JsonSerializer.Serialize(json),Encoding.UTF8,
                    "application/json")
            });
        }
    }
}
