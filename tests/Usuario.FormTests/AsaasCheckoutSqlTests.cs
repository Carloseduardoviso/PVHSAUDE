using System.Net;
using System.Text;
using System.Text.Json;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class AsaasCheckoutSqlTests
{
    private static void Check(bool ok, string description)
    {
        if (!ok) throw new Exception("FAIL: " + description);
        Console.WriteLine("PASS: " + description);
    }

    private static async Task Reject<T>(Func<Task> operation, string description) where T : Exception
    {
        try { await operation(); throw new Exception("FAIL: " + description); }
        catch (T) { Console.WriteLine("PASS: " + description); }
    }

    public static async Task Run()
    {
        var database = "PVHSAUDE_Checkout_" + Guid.NewGuid().ToString("N")[..10];
        var options = new DbContextOptionsBuilder<Context>()
            .UseSqlServer("Server=(localdb)\\MSSQLLocalDB;Database=" + database +
                ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20")
            .Options;
        await using var db = new Context(options, null!);
        try
        {
            await db.Database.MigrateAsync();
            await AsaasSandboxFinanceiroStrictTests.Mark(db);
            Check(db.Database.GetDbConnection().Database == database, "Checkout testado em SQL isolado");
            var plano = new Plano("Plano checkout", null, 80m, Periodicidade.Mensal, null);
            var adesao = new IntencaoVenda("Pagador Teste", "teste@example.invalid", "69999999999",
                "529.982.247-25", plano.Id, plano.Nome, plano.Valor, 0, "Endereco", "");
            var adesaoTimeout = new IntencaoVenda("Segundo Pagador", "teste2@example.invalid", "69999999999",
                "529.982.247-25", plano.Id, plano.Nome, plano.Valor, 0, "Endereco", "");
            db.AddRange(plano, adesao, adesaoTimeout);
            await db.SaveChangesAsync();

            static IConfiguration Config(bool enabled) =>
                AsaasSandboxFinanceiroStrictTests.Config(new Dictionary<string, string?>
                {
                    ["Asaas:Enabled"] = "true", ["Asaas:Environment"] = "Sandbox",
                    ["Asaas:SandboxWritesEnabled"] = "true",
                    ["Asaas:SandboxCheckoutEnabled"] = enabled.ToString()
                });

            var fake = new FakeAsaas();
            using var http = new HttpClient(fake);
            await using var context = new Context(options, null!);
            AsaasAdesaoCheckoutService NewCheckout(Context ctx, IConfiguration cfg)
            {
                var api = new AsaasSandboxOperacoesClient(http, cfg);
                var reservations = new AsaasCobrancaReservaStore(ctx);
                return new AsaasAdesaoCheckoutService(ctx, api, reservations,
                    new AsaasCobrancaOrquestrador(reservations, api, cfg), cfg);
            }

            var checkout = NewCheckout(context, Config(true));
            var disabled = NewCheckout(context, Config(false));
            await Reject<InvalidOperationException>(() =>
                disabled.GarantirClienteAsync(adesao.Id, default), "Checkout desabilitado bloqueado");
            Check(await db.AsaasClientes.CountAsync() == 0 && fake.Requests.Count == 0,
                "Checkout desligado nao grava nem chama Asaas");

            var vencimento = DateTime.UtcNow.Date.AddDays(5);
            await Reject<ArgumentException>(() =>
                checkout.PrepararCobrancaAsync(adesao.Id, "CASH", vencimento, default),
                "Meio nao suportado rejeitado");
            await Reject<ArgumentOutOfRangeException>(() =>
                checkout.PrepararCobrancaAsync(adesao.Id, "PIX", vencimento.AddDays(40), default),
                "Vencimento fora da janela rejeitado");
            Check(fake.Requests.Count == 0, "Validacoes nao chamaram Asaas");

            // Cliente: primeiro GET, depois POST. Cobranca: primeiro GET, depois POST.
            fake.Enqueue(AsaasSandboxEmissaoStrictTests.EmptyList);
            fake.Enqueue("""{"id":"cus_teste","externalReference":"__CLIENT__","notificationDisabled":true,"deleted":false}""");
            var cliente = await checkout.GarantirClienteAsync(adesao.Id, default);
            Check(cliente?.Id == "cus_teste" && fake.Requests.Select(x => x.Method)
                .SequenceEqual(["GET", "POST"]), "Cliente criado uma unica vez no Sandbox simulado");
            var storedClient = await db.AsaasClientes.AsNoTracking().SingleAsync();
            Check(storedClient.TentativaCriacaoEmUtc.HasValue &&
                storedClient.ClienteAsaasId == "cus_teste", "Tentativa e vinculo do cliente persistidos");
            var again = await checkout.GarantirClienteAsync(adesao.Id, default);
            Check(again?.Id == "cus_teste" && fake.Requests.Count == 2,
                "Cliente ja vinculado nao gera novo HTTP");

            fake.Enqueue(AsaasSandboxEmissaoStrictTests.EmptyList);
            fake.Enqueue("""{"id":"pay_teste","externalReference":"__PAYMENT__","status":"PENDING","value":80,"customer":"cus_teste","billingType":"PIX","deleted":false,"invoiceUrl":"https://sandbox.asaas.com/i/teste"}""");
            var charge = await checkout.PrepararCobrancaAsync(adesao.Id, "PIX", vencimento, default);
            Check(charge?.Id == "pay_teste" && fake.Requests.Select(x => x.Method)
                .SequenceEqual(["GET", "POST", "GET", "POST"]),
                "Cobranca consulta antes de um unico POST");
            Check(charge?.UrlFatura == "https://sandbox.asaas.com/i/teste",
                "Checkout devolve link de fatura do Sandbox");
            var stored = await db.AsaasCobrancas.AsNoTracking().SingleAsync();
            Check(stored.Estado == "Criada" && stored.CobrancaAsaasId == "pay_teste" &&
                stored.IntencaoVendaId == adesao.Id && stored.Valor == adesao.ValorTotal,
                "Cobranca vinculada ao pedido e valor calculado no servidor");
            await Reject<InvalidOperationException>(() =>
                checkout.PrepararCobrancaAsync(adesao.Id, "BOLETO", vencimento, default),
                "Outra forma de pagamento nao substitui cobranca criada");
            var retry = await checkout.PrepararCobrancaAsync(adesao.Id, "PIX", vencimento, default);
            Check(retry?.Id == "pay_teste" && fake.Requests.Count == 4,
                "Reentrada do checkout nao repete criacao");

            // Falha apos envio de cliente: o proximo acesso consulta, mas nao tenta outro POST.
            fake.Enqueue(AsaasSandboxEmissaoStrictTests.EmptyList);
            fake.FailNextPost = true;
            await Reject<HttpRequestException>(() =>
                checkout.GarantirClienteAsync(adesaoTimeout.Id, default),
                "Timeout simulado conserva tentativa de cliente");
            var totalCalls = fake.Requests.Count;
            fake.Enqueue(AsaasSandboxEmissaoStrictTests.EmptyList);
            var incerto = await checkout.GarantirClienteAsync(adesaoTimeout.Id, default);
            Check(incerto is null && fake.Requests.Count == totalCalls + 1 &&
                fake.Requests[^1].Method == "GET",
                "Timeout nao autoriza repeticao de POST");
            Check((await db.AsaasClientes.AsNoTracking()
                .SingleAsync(x => x.IntencaoVendaId == adesaoTimeout.Id)).TentativaCriacaoEmUtc.HasValue,
                "Banco preserva tentativa incerta para reconciliacao");
            Check(await db.AsaasCobrancas.AsNoTracking().CountAsync() == 1,
                "Falha de criacao nao emite cobranca para segundo pedido");

            // Concorrencia real: a primeira chamada fica pausada durante o POST
            // e a segunda nao pode repetir a criacao do mesmo cliente.
            var concorrente = new IntencaoVenda("Cliente Concorrente", "concorrencia@example.invalid",
                "69999999999", "52998224725", plano.Id, plano.Nome, plano.Valor, 0, "Endereco", "");
            db.IntencoesVenda.Add(concorrente);
            await db.SaveChangesAsync();
            var handlerConcorrente = new HandlerConcorrente();
            using var httpConcorrente = new HttpClient(handlerConcorrente);
            await using var db1 = new Context(options, null!);
            await using var db2 = new Context(options, null!);
            AsaasAdesaoCheckoutService NovoServicoConcorrente(Context banco)
            {
                var cfg = Config(true);
                var api = new AsaasSandboxOperacoesClient(httpConcorrente, cfg);
                var reserva = new AsaasCobrancaReservaStore(banco);
                return new AsaasAdesaoCheckoutService(banco, api, reserva,
                    new AsaasCobrancaOrquestrador(reserva, api, cfg), cfg);
            }
            var criacao1 = NovoServicoConcorrente(db1).GarantirClienteAsync(concorrente.Id, default);
            await handlerConcorrente.PrimeiroPostIniciado.Task.WaitAsync(TimeSpan.FromSeconds(15));
            var tentativa2 = await NovoServicoConcorrente(db2)
                .GarantirClienteAsync(concorrente.Id, default);
            Check(tentativa2 is null && handlerConcorrente.Posts == 1,
                "Segunda execucao simultanea nao cria outro cliente");
            handlerConcorrente.LiberarPrimeiroPost.TrySetResult();
            var finalizado = await criacao1.WaitAsync(TimeSpan.FromSeconds(15));
            Check(finalizado?.Id == "cus_concorrente" && handlerConcorrente.Posts == 1 &&
                (await db.AsaasClientes.AsNoTracking()
                    .SingleAsync(x => x.IntencaoVendaId == concorrente.Id)).ClienteAsaasId ==
                    "cus_concorrente",
                "Primeira execucao vincula cliente unico apos POST concorrente");

            var postedCustomer = fake.Requests.First(x => x.Path.EndsWith("/customers") && x.Method == "POST");
            using var posted = JsonDocument.Parse(postedCustomer.Body!);
            Check(posted.RootElement.GetProperty("cpfCnpj").GetString() == "52998224725",
                "Cliente usa CPF normalizado pelo backend");
            Check(await db.AsaasBaixas.CountAsync() == 0 &&
                (await db.IntencoesVenda.AsNoTracking().SingleAsync(x => x.Id == adesao.Id))
                    .Status == StatusIntencaoVenda.AguardandoPagamento,
                "Checkout nao reconhece pagamento sem webhook");
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }

    private sealed class HandlerConcorrente : HttpMessageHandler
    {
        public TaskCompletionSource PrimeiroPostIniciado { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource LiberarPrimeiroPost { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Posts { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken ct)
        {
            if (AsaasSandboxFinanceiroStrictTests.IsAccount(request)) return AsaasSandboxFinanceiroStrictTests.AccountResponse();
            if (request.Method == HttpMethod.Get)
                return Responder(AsaasSandboxEmissaoStrictTests.EmptyList);
            if (request.Method != HttpMethod.Post)
                throw new InvalidOperationException("Metodo inesperado.");
            Posts++;
            PrimeiroPostIniciado.TrySetResult();
            await LiberarPrimeiroPost.Task.WaitAsync(ct);
            using var corpo = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            var referencia = corpo.RootElement.GetProperty("externalReference").GetString();
            return Responder(JsonSerializer.Serialize(new {
                id = "cus_concorrente", externalReference = referencia, notificationDisabled=true, deleted=false
            }));
        }

        private static HttpResponseMessage Responder(string json) =>
            new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }

    private sealed record Request(string Method, string Path, string? Body);
    private sealed class FakeAsaas : HttpMessageHandler
    {
        private readonly Queue<string> responses = new();
        public List<Request> Requests { get; } = [];
        public bool FailNextPost { get; set; }
        public void Enqueue(string response) => responses.Enqueue(response);
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken ct)
        {
            if (AsaasSandboxFinanceiroStrictTests.IsAccount(request)) return AsaasSandboxFinanceiroStrictTests.AccountResponse();
            var content = request.Content is null ? null :
                await request.Content.ReadAsStringAsync(ct);
            Requests.Add(new Request(request.Method.Method, request.RequestUri!.AbsolutePath, content));
            if (FailNextPost && request.Method == HttpMethod.Post)
            {
                FailNextPost = false;
                throw new HttpRequestException("Falha de rede simulada");
            }
            if (!responses.TryDequeue(out var json))
                throw new InvalidOperationException("HTTP inesperado no teste");
            if (json.Contains("__CLIENT__", StringComparison.Ordinal))
            {
                var requestJson = JsonDocument.Parse(content!);
                json = json.Replace("__CLIENT__",
                    requestJson.RootElement.GetProperty("externalReference").GetString());
            }
            if (json.Contains("__PAYMENT__", StringComparison.Ordinal))
            {
                var requestJson = JsonDocument.Parse(content!);
                json = json.Replace("__PAYMENT__",
                    requestJson.RootElement.GetProperty("externalReference").GetString());
            }
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        }
    }
}
