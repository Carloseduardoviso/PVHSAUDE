using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Application.ViewModels;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class AsaasCheckoutParceladoPublicoSqlTests
{
    private static int checks;
    private static void Check(bool ok, string detail)
    {
        if (!ok) throw new Exception("FAIL: " + detail);
        Console.WriteLine("PASS: " + detail);
        checks++;
    }
    private static async Task Reject<T>(Func<Task> act, string detail) where T : Exception
    {
        try { await act(); }
        catch (T) { Check(true, detail); return; }
        throw new Exception("FAIL: " + detail);
    }
    public static async Task Run()
    {
        var name = "PVH_AsaasCheckoutParc_" + Guid.NewGuid().ToString("N")[..9];
        var opts = new DbContextOptionsBuilder<Context>().UseSqlServer(
            "Server=(localdb)\\MSSQLLocalDB;Database=" + name +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
        var config = AsaasSandboxFinanceiroStrictTests.Config(
            new Dictionary<string,string?> {
                ["Asaas:Enabled"]="true",["Asaas:Environment"]="Sandbox",
                ["Asaas:SandboxWritesEnabled"]="true",
                ["Asaas:SandboxCheckoutEnabled"]="true",
                ["Asaas:SandboxPublicCheckoutEnabled"]="true",
                ["Asaas:Parcelamento:Enabled"]="true",
                ["Asaas:Parcelamento:EmissaoSandboxEnabled"]="true",
                ["Asaas:Parcelamento:PublicCheckoutSandboxEnabled"]="false",
                ["Asaas:Parcelamento:VersaoPolitica"]="v1-teste",
                ["Asaas:Parcelamento:MaximoParcelas"]="3"
            });
        await using var db = new Context(opts,null!);
        try
        {
            await db.Database.MigrateAsync();
            await AsaasSandboxFinanceiroStrictTests.Mark(db);
            var plano = new Plano("Plano Checkout Parc",null,100m,Periodicidade.Mensal,null);
            db.Planos.Add(plano); await db.SaveChangesAsync();
            var fake = new MockParcelado();
            using var http = new HttpClient(fake);
            var api = new AsaasSandboxOperacoesClient(http,config);
            var reservas = new AsaasCobrancaReservaStore(db);
            var adesao = new AsaasAdesaoCheckoutService(db,api,reservas,
                new AsaasCobrancaOrquestrador(reservas,api,config),config);
            var orquestrador = new AsaasParcelamentoOrquestrador(reservas,api,
                new AsaasParcelasControleService(db),config);
            var parcelado = new AsaasCheckoutParceladoPublicoService(db,adesao,
                reservas,orquestrador,config);
            var checkout = new AsaasCheckoutPublicoService(db,adesao,api,config,parcelado);
            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var proposta = new IntencaoVendaEntradaVm {
                Nome="Checkout Parcelado", Email="parcelado@example.invalid",
                Telefone="69999999999",Cpf="529.982.247-25",
                DataNascimento=new DateTime(1995,3,12),PlanoId=plano.Id,
                QuantidadeDependentes=0,Endereco="Rua teste, 100, Porto Velho",
                Dependentes="[]"
            };
            Check(!parcelado.Habilitado,"Opt-in publico de parcelamento desativado por padrao.");
            var legadoApi = JsonSerializer.Deserialize<PVHSAUDE.Api.Controllers.AsaasCheckoutPublicoController.EmissaoPedido>(
                """{"meio":"PIX"}""", new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            var legadoWeb = JsonSerializer.Deserialize<PVHSAUDE.Web.Controllers.CarteirinhaController.MeioCheckout>(
                """{"meio":"PIX"}""", new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            Check(legadoApi?.QuantidadeParcelas == 1 &&
                legadoWeb?.QuantidadeParcelas == 1 &&
                legadoApi.ValorTotalAceito is null && legadoWeb.ValorTotalAceito is null,
                "Contrato antigo sem parcelas segue com 1x por padrao no API e Web.");
            await checkout.CriarAsync(token,proposta,default);
            await Reject<InvalidOperationException>(
                () => checkout.EmitirAsync(token,"CREDIT_CARD",default,3,100m,"v1-teste"),
                "Flag desativada bloqueia antes de cliente ou cobranca Asaas.");
            Check(fake.Posts==0 && await db.AsaasCobrancas.CountAsync()==0,
                "Bloqueio nao reserva, nao cria nem envia POST.");
            config["Asaas:Parcelamento:PublicCheckoutSandboxEnabled"]="true";
            Check(parcelado.Habilitado,"Opt-in independente ativa apenas Sandbox.");
            config["Asaas:Parcelamento:VersaoPolitica"]="";
            Check(!parcelado.Habilitado,
                "Versao da politica ausente desabilita checkout parcelado.");
            config["Asaas:Parcelamento:VersaoPolitica"]="v1-teste";
            await Reject<ArgumentException>(
                () => checkout.EmitirAsync(token,"PIX",default,3,100m),
                "Parcelamento de PIX rejeitado na rota publica.");
            await Reject<ArgumentException>(
                () => checkout.EmitirAsync(token,"CREDIT_CARD",default,3,null),
                "Preco total aceito obrigatorio.");
            await Reject<InvalidOperationException>(
                () => checkout.EmitirAsync(token,"CREDIT_CARD",default,3,100m),
                "Sem aceite da versao comercial a emissao e bloqueada.");
            await Reject<InvalidOperationException>(
                () => checkout.EmitirAsync(token,"CREDIT_CARD",default,3,100m,"v0-antiga"),
                "Versao comercial obsoleta bloqueia antes de qualquer envio.");
            await Reject<InvalidOperationException>(
                () => checkout.EmitirAsync(token,"CREDIT_CARD",default,3,99.99m,"v1-teste"),
                "Preco adulterado no navegador rejeitado pelo SQL comercial.");
            Check(fake.Posts==0 && await db.AsaasCobrancas.CountAsync()==0,
                "Escolhas adulteradas nao geram HTTP nem reserva.");
            var criado = await checkout.EmitirAsync(token,"CREDIT_CARD",default,3,100m,"v1-teste")
                ?? throw new Exception("FAIL: checkout nao retornou");
            Check(criado.QuantidadeParcelas==3 && criado.Valor==100m &&
                criado.ValorOriginal==100m && criado.Meio=="CREDIT_CARD" &&
                criado.UrlPagamento=="https://sandbox.asaas.com/i/pagamento-teste",
                "Checkout publico apresenta total e link oficial de 3 parcelas.");
            Check(fake.CustomerPosts==1 && fake.Posts==1,
                "Cliente e agrupamento criados com no maximo um POST cada.");
            using(var doc=JsonDocument.Parse(fake.LastPost!))
                Check(doc.RootElement.GetProperty("installmentCount").GetInt32()==3 &&
                    doc.RootElement.GetProperty("totalValue").GetDecimal()==100m &&
                    !doc.RootElement.TryGetProperty("value",out _) &&
                    !doc.RootElement.TryGetProperty("creditCard",out _) &&
                    !doc.RootElement.TryGetProperty("creditCardToken",out _),
                    "Payload Asaas sem dados do cartao nem value de cobranca avulsa.");
            var vinculo = await db.AsaasCobrancas.AsNoTracking()
                .SingleAsync(x=>x.IntencaoVendaId!=null);
            Check(vinculo.QuantidadeParcelas==3 && vinculo.Valor==100m &&
                vinculo.VersaoPoliticaParcelamento=="v1-teste" &&
                await db.AsaasParcelas.CountAsync(x=>x.AsaasCobrancaVinculoId==vinculo.Id)==3,
                "Snapshot de preco e ledger individual persistidos.");
            var novo = await checkout.EmitirAsync(token,"CREDIT_CARD",default,3,100m,"v1-teste");
            Check(novo?.UrlPagamento==criado.UrlPagamento &&
                fake.Posts==1 && fake.CustomerPosts==1,
                "Reenvio identico usa GET autenticado, nunca segundo POST.");
            await Reject<InvalidOperationException>(
                () => checkout.EmitirAsync(token,"CREDIT_CARD",default,2,100m,"v1-teste"),
                "Tentativa de mudar quantidade apos reserva bloqueada.");
            Check(fake.Posts==1,"Alteracao de plano nao permite segunda cobranca.");
            fake.Status="RECEIVED";
            Check((await checkout.ConsultarAsync(token,default))?.UrlPagamento is null,
                "Link deixa de ser oferecido apos recebimento da primeira parcela.");
            fake.Status="PENDING"; fake.Url="https://evil.example/i/payment";
            Check((await checkout.ConsultarAsync(token,default))?.UrlPagamento is null,
                "Dominio de pagamento inseguro nunca e exibido.");
            fake.Url="https://sandbox.asaas.com/i/pagamento-teste";
            fake.IndividualValue=99m;
            Check((await checkout.ConsultarAsync(token,default))?.UrlPagamento is null,
                "GET individual divergente do ledger remoto bloqueia fatura parcelada.");
            fake.IndividualValue=null;
            config["Asaas:Environment"]="Production";
            Check(!parcelado.Habilitado,"Production sempre desliga checkout parcelado.");
            Check(await db.AsaasBaixas.CountAsync()==0 &&
                (await db.IntencoesVenda.AsNoTracking().SingleAsync()).Status==
                    StatusIntencaoVenda.AguardandoPagamento,
                "Emissao nao quita adesao nem libera carteirinha.");
            Console.WriteLine($"Checkout publico parcelado SQL: {checks} verificacoes.");
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }

    private sealed class MockParcelado:HttpMessageHandler
    {
        public int Posts {get;private set;}
        public int CustomerPosts {get;private set;}
        public string? LastPost {get;private set;}
        public string Status {get;set;}="PENDING";
        public decimal? IndividualValue {get;set;}
        public string Url {get;set;}="https://sandbox.asaas.com/i/pagamento-teste";
        private string reference="";
        private bool exists;
        private object Parcela(int numero)=>new {
            id="pay_parc_"+numero,installment="ins_parc",installmentNumber=numero,
            customer="cus_teste",billingType="CREDIT_CARD",externalReference=reference,
            value=numero==3?33.34m:33.33m,status=Status,invoiceUrl=Url
        };
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,CancellationToken ct)
        {
            if (AsaasSandboxFinanceiroStrictTests.IsAccount(request)) return AsaasSandboxFinanceiroStrictTests.AccountResponse();
            string path=request.RequestUri!.AbsolutePath;
            object json;
            if(path.EndsWith("/customers"))
            {
                if(request.Method==HttpMethod.Get)
                    json=new {@object="list",data=Array.Empty<object>(),hasMore=false,limit=2,offset=0,totalCount=0};
                else if(request.Method==HttpMethod.Post)
                {
                    CustomerPosts++;
                    using var body=JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
                    json=new{id="cus_teste",externalReference=
                        body.RootElement.GetProperty("externalReference").GetString(),notificationDisabled=true,deleted=false};
                }
                else throw new InvalidOperationException("Cliente HTTP nao permitido.");
            }
            else if(path.EndsWith("/payments") && path.Contains("/installments/"))
                json=new{data=Enumerable.Range(1,3).Select(Parcela).ToArray(),hasMore=false};
            else if(path.EndsWith("/payments"))
            {
                if(request.Method==HttpMethod.Get)
                {
                    var param=request.RequestUri.Query.TrimStart('?').Split('&')
                        .Single(x=>x.StartsWith("externalReference="));
                    reference=Uri.UnescapeDataString(param["externalReference=".Length..]);
                    json=new{data=exists?Enumerable.Range(1,3).Select(Parcela).ToArray():[],
                        hasMore=false};
                }
                else if(request.Method==HttpMethod.Post)
                {
                    Posts++;LastPost=await request.Content!.ReadAsStringAsync(ct);
                    using var body=JsonDocument.Parse(LastPost);
                    reference=body.RootElement.GetProperty("externalReference").GetString()!;
                    exists=true;json=Parcela(1);
                }
                else throw new InvalidOperationException("HTTP nao permitido.");
            }
            else if(path.EndsWith("/payments/pay_parc_1") && request.Method==HttpMethod.Get)
                json=new {id="pay_parc_1",installment="ins_parc",installmentNumber=1,
                    customer="cus_teste",billingType="CREDIT_CARD",externalReference=reference,
                    value=IndividualValue ?? 33.33m,status=Status,invoiceUrl=Url};
            else throw new InvalidOperationException("HTTP inesperado: "+path);
            return new HttpResponseMessage(HttpStatusCode.OK) {Content=new StringContent(
                JsonSerializer.Serialize(json),Encoding.UTF8,"application/json")};
        }
    }
}
