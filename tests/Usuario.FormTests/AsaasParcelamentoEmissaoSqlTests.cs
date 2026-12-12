using System.Net;
using System.Text;
using System.Text.Json;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class AsaasParcelamentoEmissaoSqlTests
{
    private static int checks;
    private static void Check(bool ok, string descricao)
    {
        if (!ok) throw new Exception("FAIL: " + descricao);
        Console.WriteLine("PASS: " + descricao); checks++;
    }

    private static IConfiguration Config(bool enabled = true)
    {
        var data = new Dictionary<string, string?> {
            ["Asaas:Enabled"] = "true", ["Asaas:Environment"] = "Sandbox",
            ["Asaas:SandboxWritesEnabled"] = "true",
            ["Asaas:SandboxCheckoutEnabled"] = "true",
            ["Asaas:Parcelamento:Enabled"] = "true",
            ["Asaas:Parcelamento:EmissaoSandboxEnabled"] = enabled.ToString(),
            ["Asaas:ApiKey"] = "$aact_hmlg_mock-sem-valor-real"
        };
        return new ConfigurationBuilder().AddInMemoryCollection(data).Build();
    }

    private static async Task Falha<T>(Func<Task> trabalho, string descricao) where T : Exception
    {
        try { await trabalho(); throw new Exception("FAIL: " + descricao); }
        catch (T) { Check(true, descricao); }
    }

    public static async Task Run()
    {
        var banco = "PVHSAUDE_ParcPost_" + Guid.NewGuid().ToString("N")[..10];
        var opts = new DbContextOptionsBuilder<Context>()
            .UseSqlServer("Server=(localdb)\\MSSQLLocalDB;Database=" + banco +
                ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
        await using var db = new Context(opts, null!);
        try
        {
            await db.Database.MigrateAsync();
            var plano = new Plano("Plano Parcelado", null, 100m, Periodicidade.Mensal, null);
            db.Add(plano);
            var nomes = new[] { "Primeira", "Timeout", "Recuperada", "Divergencia" };
            var pedidos = nomes.Select(nome => new IntencaoVenda(nome, nome + "@example.invalid",
                "69999999999", "52998224725", plano.Id, plano.Nome, plano.Valor,
                0, "Endereco teste", "")).ToArray();
            db.AddRange(pedidos);
            await db.SaveChangesAsync();
            var cfg = Config();
            foreach (var pedido in pedidos)
            {
                var store = new AsaasCobrancaReservaStore(db);
                await store.ReservarParcelamentoAdesaoAsync(
                    pedido.Id, 3, DateTime.UtcNow.Date.AddDays(7), "politica-v1", cfg, default);
            }
            Check(await db.AsaasCobrancas.CountAsync() == 4, "Quatro reservas isoladas antes dos POSTs.");

            var handler1 = new MockParcelas();
            using var http1 = new HttpClient(handler1);
            var store1 = new AsaasCobrancaReservaStore(db);
            var api1 = new AsaasSandboxOperacoesClient(http1, cfg);
            var ledger = new AsaasParcelasControleService(db);
            var orch1 = new AsaasParcelamentoOrquestrador(store1, api1, ledger, cfg);
            var ok = await orch1.ProcessarAsync(pedidos[0].Id, "cus_teste", default);
            Check(ok?.ParcelamentoId == "ins_teste" && ok.PrimeiroPagamentoId == "pay_1" &&
                handler1.Posts == 1 && handler1.Gets == 2,
                "Primeira tentativa: GET, unico POST, GET do agrupamento.");
            var persistida = await db.AsaasCobrancas.AsNoTracking().SingleAsync(
                x => x.IntencaoVendaId == pedidos[0].Id);
            Check(persistida.Estado == "Criada" && persistida.ParcelamentoAsaasId == "ins_teste" &&
                persistida.CobrancaAsaasId == "pay_1",
                "Primeiro pagamento e grupo vinculados juntos apos conferencia.");
            var contabilizadas = await db.AsaasParcelas.AsNoTracking()
                .Where(x => x.AsaasCobrancaVinculoId == persistida.Id)
                .OrderBy(x => x.Numero).ToArrayAsync();
            Check(contabilizadas.Length == 3 &&
                contabilizadas.Sum(x => x.Valor) == persistida.Valor &&
                contabilizadas[0].PagamentoAsaasId == "pay_1" &&
                contabilizadas[2].PagamentoAsaasId == "pay_3",
                "Orquestrador grava todas as parcelas autenticadas no SQL sem baixa financeira.");
            using (var doc = JsonDocument.Parse(handler1.LastPost!))
                Check(doc.RootElement.GetProperty("installmentCount").GetInt32() == 3 &&
                    doc.RootElement.GetProperty("totalValue").GetDecimal() == 100m &&
                    !doc.RootElement.TryGetProperty("value", out _) &&
                    !doc.RootElement.TryGetProperty("creditCard", out _) &&
                    !doc.RootElement.TryGetProperty("creditCardToken", out _),
                    "POST oficial parcelado sem valor avulso nem dados de cartao.");
            // Simula interrupcao apos o vinculo do grupo, mas antes do registro do ledger.
            db.AsaasParcelas.RemoveRange(await db.AsaasParcelas
                .Where(x => x.AsaasCobrancaVinculoId == persistida.Id).ToListAsync());
            await db.SaveChangesAsync();
            Check(await db.AsaasParcelas.CountAsync(x => x.AsaasCobrancaVinculoId == persistida.Id) == 0,
                "Falha artificial do ledger reproduzida apenas no SQL de teste.");
            var reentrada = await orch1.ProcessarAsync(pedidos[0].Id, "cus_teste", default);
            Check(reentrada?.ParcelamentoId == "ins_teste" &&
                handler1.Posts == 1 && handler1.Gets == 4,
                "Reentrada vinculada valida grupo com GET, sem repetir POST.");
            Check(await db.AsaasParcelas.CountAsync(x => x.AsaasCobrancaVinculoId == persistida.Id) == 3,
                "Reentrada reconstitui as tres parcelas pelo GET autentico do grupo.");
            var novamente = await orch1.ProcessarAsync(pedidos[0].Id, "cus_teste", default);
            Check(novamente?.ParcelamentoId == "ins_teste" &&
                await db.AsaasParcelas.CountAsync(x => x.AsaasCobrancaVinculoId == persistida.Id) == 3 &&
                handler1.Posts == 1, "Repetir sincronizacao nao cria registro nem POST duplicado.");

            // Uma parcela isolada jamais pode quitar a adesao nem gerar baixa avulsa.
            var eventoRecebido = new AsaasEventoWebhook(
                "evt_parcela_recebida", "PAYMENT_RECEIVED", "pay_1");
            eventoRecebido.ConfirmarProcessamento();
            var eventoPendente = new AsaasEventoWebhook(
                "evt_parcela_pendente", "PAYMENT_RECEIVED", "pay_1");
            db.AsaasEventos.AddRange(eventoRecebido, eventoPendente);
            await db.SaveChangesAsync();
            var cfgFin = new ConfigurationBuilder().AddInMemoryCollection(
                new Dictionary<string, string?> {
                    ["Asaas:Environment"] = "Sandbox",
                    ["Asaas:Enabled"] = "true",
                    ["Asaas:SandboxWebhooksEnabled"] = "true",
                    ["Asaas:SandboxFinancialPostingEnabled"] = "true",
                    ["Asaas:ApiKey"] = "$aact_hmlg_mock-sem-valor-real"
                }).Build();
            int consultasAntes = handler1.Gets;
            var conciliadorAvulso = new AsaasWebhookConciliador(db, api1, cfgFin);
            var baixaAvulsa = new AsaasBaixaFinanceiraService(db, api1, cfgFin);
            Check(!await conciliadorAvulso.ConciliarAsync(eventoPendente.EventoId, default) &&
                !await baixaAvulsa.AplicarAsync(eventoRecebido.EventoId, default),
                "Webhook e baixa avulsos ignoram primeira parcela do agrupamento.");
            Check(await db.AsaasBaixas.CountAsync() == 0 &&
                (await db.IntencoesVenda.AsNoTracking().SingleAsync(
                    x => x.Id == pedidos[0].Id)).Status == StatusIntencaoVenda.AguardandoPagamento &&
                handler1.Gets == consultasAntes,
                "Primeira parcela nao libera adesao nem executa consultas financeiras indevidas.");
            var storedFirst = await db.AsaasCobrancas.SingleAsync(
                x => x.IntencaoVendaId == pedidos[0].Id);
            await Falha<InvalidOperationException>(
                () => api1.CriarCobrancaAsync(storedFirst, "cus_teste", default),
                "Cliente avulso nao cria segunda cobranca de reserva parcelada.");

            var handler2 = new MockParcelas { TimeoutNoPost = true };
            using var http2 = new HttpClient(handler2);
            var orch2 = new AsaasParcelamentoOrquestrador(
                store1, new AsaasSandboxOperacoesClient(http2, cfg), ledger, cfg);
            await Falha<HttpRequestException>(
                () => orch2.ProcessarAsync(pedidos[1].Id, "cus_teste", default),
                "Timeout simulado interrompe primeira tentativa.");
            var estadoIncerto = await db.AsaasCobrancas.AsNoTracking().SingleAsync(
                x => x.IntencaoVendaId == pedidos[1].Id);
            Check(estadoIncerto.Estado == "ReconciliacaoPendente" &&
                estadoIncerto.ParcelamentoAsaasId is null,
                "SQL marca resultado incerto antes do POST.");
            var retornoTimeout = await orch2.ProcessarAsync(pedidos[1].Id, "cus_teste", default);
            Check(retornoTimeout is null && handler2.Posts == 1,
                "Segunda tentativa apenas GET: nao duplica POST depois do timeout.");

            var handler3 = new MockParcelas { Existing = true, GroupId = "ins_recuperada", PaymentPrefix = "pay_recuperada_" };
            using var http3 = new HttpClient(handler3);
            var orch3 = new AsaasParcelamentoOrquestrador(
                store1, new AsaasSandboxOperacoesClient(http3, cfg), ledger, cfg);
            var recuperada = await orch3.ProcessarAsync(pedidos[2].Id, "cus_teste", default);
            Check(recuperada?.ParcelamentoId == "ins_recuperada" && handler3.Posts == 0,
                "Grupo externo previamente criado e reconciliado apenas por GET.");

            var handler4 = new MockParcelas { DivergentSum = true, GroupId = "ins_divergente", PaymentPrefix = "pay_divergente_" };
            using var http4 = new HttpClient(handler4);
            var orch4 = new AsaasParcelamentoOrquestrador(
                store1, new AsaasSandboxOperacoesClient(http4, cfg), ledger, cfg);
            await Falha<InvalidOperationException>(
                () => orch4.ProcessarAsync(pedidos[3].Id, "cus_teste", default),
                "Grupo com soma diferente do total persistido e recusado.");
            var erro = await db.AsaasCobrancas.AsNoTracking().SingleAsync(
                x => x.IntencaoVendaId == pedidos[3].Id);
            Check(erro.Estado == "ReconciliacaoPendente" &&
                erro.CobrancaAsaasId is null && handler4.Posts == 1,
                "Grupo divergente nao e vinculado e nunca e reenviado.");
            await Falha<InvalidOperationException>(
                () => orch4.ProcessarAsync(pedidos[3].Id, "cus_teste", default),
                "Reentrada de grupo divergente permanece bloqueada.");
            Check(handler4.Posts == 1, "Falha de reconciliacao nao autoriza segundo POST.");

            var cfgOff = Config(enabled: false);
            var handlerOff = new MockParcelas();
            using var httpOff = new HttpClient(handlerOff);
            var orchOff = new AsaasParcelamentoOrquestrador(
                store1, new AsaasSandboxOperacoesClient(httpOff, cfgOff), ledger, cfgOff);
            await Falha<InvalidOperationException>(
                () => orchOff.ProcessarAsync(pedidos[0].Id, "cus_teste", default),
                "Flag de emissao desligada bloqueia tudo.");
            Check(handlerOff.Posts == 0 && handlerOff.Gets == 0,
                "Flag desabilitada impede qualquer HTTP.");
            Console.WriteLine("Asaas parcelas SQL+mock: " + checks + " verificacoes.");
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }

    private sealed class MockParcelas : HttpMessageHandler
    {
        public bool Existing { get; set; }
        public bool TimeoutNoPost { get; set; }
        public bool DivergentSum { get; set; }
        public int Posts { get; private set; }
        public int Gets { get; private set; }
        public string? LastPost { get; private set; }
        public string GroupId { get; set; } = "ins_teste";
        public string PaymentPrefix { get; set; } = "pay_";

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (request.Method == HttpMethod.Get)
            {
                Gets++;
                if (path.EndsWith("/payments") && path.Contains("/installments/"))
                    return Json(new { data = Parcelas(LastRef), hasMore = false });
                if (path.EndsWith("/payments"))
                {
                    var campo = request.RequestUri!.Query.TrimStart('?').Split('&')
                        .FirstOrDefault(x => x.StartsWith("externalReference=", StringComparison.Ordinal));
                    if (campo is null) throw new InvalidOperationException("GET sem referencia.");
                    LastRef = Uri.UnescapeDataString(campo["externalReference=".Length..]);
                    return Json(new { data = Existing ? Parcelas(LastRef) : Array.Empty<object>(),
                        hasMore = false });
                }
                throw new InvalidOperationException("GET inesperado: " + path);
            }
            if (request.Method != HttpMethod.Post || !path.EndsWith("/payments"))
                throw new InvalidOperationException("POST inesperado.");
            Posts++;
            LastPost = await request.Content!.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(LastPost);
            LastRef = doc.RootElement.GetProperty("externalReference").GetString()!;
            if (TimeoutNoPost)
                throw new HttpRequestException("Timeout de teste apos inicio de envio.");
            Existing = true;
            return Json(Parcelas(LastRef)[0]);
        }

        private string LastRef { get; set; } = "";

        private object[] Parcelas(string referencia) => Enumerable.Range(1, 3).Select(i =>
            (object)new {
                id = PaymentPrefix + i,
                installment = GroupId,
                installmentNumber = i,
                externalReference = referencia,
                customer = "cus_teste",
                billingType = "CREDIT_CARD",
                status = "PENDING",
                value = i == 3 ? (DivergentSum ? 34.34m : 33.34m) : 33.33m,
                invoiceUrl = "https://sandbox.asaas.com/i/teste"
            }).ToArray();

        private static HttpResponseMessage Json(object obj) =>
            new(HttpStatusCode.OK) { Content = new StringContent(
                JsonSerializer.Serialize(obj), Encoding.UTF8, "application/json") };
    }
}
