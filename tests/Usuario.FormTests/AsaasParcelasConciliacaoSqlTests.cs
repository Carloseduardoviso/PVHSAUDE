using System.Net;
using System.Text;
using System.Text.Json;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class AsaasParcelasConciliacaoSqlTests
{
    private static int checks;
    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException("FAIL: " + message);
        checks++;
        Console.WriteLine("PASS: " + message);
    }
    private static async Task Reject(Func<Task> action, string message)
    {
        try { await action(); } catch (Exception erro) when (erro is InvalidOperationException or ArgumentException) { Check(true, message); return; }
        throw new Exception("FAIL: " + message);
    }
    private static IConfiguration Flags(bool enabled = true, bool reprocessamento = false) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Asaas:Environment"] = "Sandbox",
            ["Asaas:Enabled"] = enabled.ToString(),
            ["Asaas:SandboxWebhooksEnabled"] = "true",
            ["Asaas:Parcelamento:ReprocessamentoSandboxEnabled"] = reprocessamento.ToString(),
            ["Asaas:ApiKey"] = "$aact_hmlg_mock-sem-valor-real"
        }).Build();

    public static async Task Run()
    {
        string dbname = "PVHSAUDE_ParcRecon_" + Guid.NewGuid().ToString("N")[..10];
        var options = new DbContextOptionsBuilder<Context>().UseSqlServer(
            "Server=(localdb)\\MSSQLLocalDB;Database=" + dbname +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
        await using var db = new Context(options, null!);
        try
        {
            await db.Database.MigrateAsync();
            var plano = new Plano("Plano conciliacao", null, 100m, Periodicidade.Mensal, null);
            var adesao = new IntencaoVenda("Teste conciliação", "teste@example.invalid",
                "69999999999", "52998224725", plano.Id, plano.Nome, plano.Valor,
                0, "Endereco teste", "");
            var cliente = new AsaasClienteVinculo(null, adesao.Id);
            cliente.VincularCliente("cus_parcelas");
            db.AddRange(plano, adesao, cliente);
            await db.SaveChangesAsync();

            var reserva = new AsaasCobrancaVinculo(adesao.Id, null, adesao.Id, 100m,
                DateTime.UtcNow.Date.AddDays(7), "CREDIT_CARD");
            reserva.ConfigurarParcelamento(3, 100m, 100m, "v1");
            reserva.MarcarResultadoIncerto();
            reserva.VincularCobranca("pay_recon_1");
            reserva.VincularParcelamentoAsaas("ins_recon");
            db.AsaasCobrancas.Add(reserva);
            await db.SaveChangesAsync();
            var ledger = new AsaasParcelasControleService(db);
            await ledger.RegistrarGrupoConferidoAsync(reserva.Id,
                new [] {new AsaasParcelaVerificada("pay_recon_1",1,33.33m),
                    new AsaasParcelaVerificada("pay_recon_2",2,33.33m),
                    new AsaasParcelaVerificada("pay_recon_3",3,33.34m)}, default);
            var mock = new MockPayment { ReferenciaTeste = reserva.ReferenciaExterna };
            using var http = new HttpClient(mock);
            var config = Flags();
            var asaas = new AsaasSandboxOperacoesClient(http, config);
            var svc = new AsaasParcelasConciliador(db, asaas, config);
            async Task CriarEvento(string id, string tipo, string payment)
            {
                db.AsaasEventos.Add(new AsaasEventoWebhook(id,tipo,payment));
                await db.SaveChangesAsync();
            }

            await CriarEvento("evt_receber", "PAYMENT_RECEIVED", "pay_recon_1");
            Check(!await svc.ConciliarAsync("evt_receber", default) && mock.Gets == 1,
                "Status PENDING remoto rejeita webhook de recebimento.");
            mock.Status = "RECEIVED";
            mock.Customer = "cus_divergente";
            Check(!await svc.ConciliarAsync("evt_receber", default),
                "Cliente diferente da adesao bloqueia conciliacao.");
            mock.Customer = "cus_parcelas";
            mock.Value = 20m;
            Check(!await svc.ConciliarAsync("evt_receber", default),
                "Valor alterado na API bloqueia conciliacao.");
            mock.Value = 33.33m;
            mock.Installment = "ins_divergente";
            Check(!await svc.ConciliarAsync("evt_receber", default),
                "Grupo diferente bloqueia conciliacao.");
            mock.Installment = "ins_recon";
            mock.Number = 2;
            Check(!await svc.ConciliarAsync("evt_receber", default),
                "Numero de parcela divergente bloqueia conciliacao.");
            mock.Number = 1;
            mock.ExternalReference = "pvh-invalido";
            await Reject(() => svc.ConciliarAsync("evt_receber", default),
                "Referencia externa com formato invalido bloqueia autenticacao.");
            mock.ExternalReference = reserva.ReferenciaExterna;
            Check(await svc.ConciliarAsync("evt_receber", default),
                "Recebimento validado com GET Asaas e registro SQL atomico.");
            Check(!await svc.ConciliarAsync("evt_receber", default),
                "Evento ja conciliado nao repete GET nem contagem.");
            var recebido = await db.AsaasParcelas.AsNoTracking().SingleAsync(x=>x.Numero==1);
            Check(recebido.Estado == "Recebida" &&
                (await db.AsaasEventos.AsNoTracking().SingleAsync(x=>x.EventoId=="evt_receber")).ProcessadoEmUtc!=null,
                "Evento e parcela persistidos apos conciliacao.");
            var resumo = await ledger.ResumirAsync(reserva.Id, default);
            Check(resumo.ValorRecebido==33.33m && !resumo.TodasRecebidas,
                "Parcela recebida nao gera quitacao integral.");
            await CriarEvento("evt_confirmada_duplicada", "PAYMENT_CONFIRMED", "pay_recon_1");
            Check(await svc.ConciliarAsync("evt_confirmada_duplicada", default),
                "Segundo evento CONFIRMED e consumido sem duplicar recebimento.");
            Check((await db.AsaasParcelas.AsNoTracking().SingleAsync(x=>x.Numero==1))
                    .EventoConfirmacaoId == "evt_receber" &&
                (await ledger.ResumirAsync(reserva.Id, default)).ValorRecebido==33.33m,
                "Id original do pagamento e valor recebido permanecem imutaveis.");
            Check(!await svc.ConciliarAsync("evt_confirmada_duplicada", default),
                "Entrega repetida do segundo evento e idempotente.");

            await CriarEvento("evt_estorno", "PAYMENT_REFUNDED", "pay_recon_1");
            mock.Status = "RECEIVED";
            Check(!await svc.ConciliarAsync("evt_estorno", default),
                "Estorno exige status REFUNDED e nao apenas webhook.");
            mock.Status = "REFUNDED";
            Check(await svc.ConciliarAsync("evt_estorno", default),
                "Estorno concluido remove parcela do saldo recebido.");
            Check((await ledger.ResumirAsync(reserva.Id, default)).ValorRecebido==0m,
                "Apos estorno saldo recebido permanece zero.");
            await CriarEvento("evt_estorno_reentregue", "PAYMENT_REFUNDED", "pay_recon_1");
            Check(await svc.ConciliarAsync("evt_estorno_reentregue", default) &&
                (await ledger.ResumirAsync(reserva.Id, default)).ParcelasEstornadas==1,
                "Segundo evento de estorno e consumido sem duplicar alteracao financeira.");

            await CriarEvento("evt_disputa", "PAYMENT_CHARGEBACK_REQUESTED", "pay_recon_2");
            mock.Status = "PENDING"; mock.Number=2; mock.Value=33.33m; mock.Id="pay_recon_2";
            Check(!await svc.ConciliarAsync("evt_disputa", default),
                "Chargeback nao confirmado por estado remoto e rejeitado.");
            mock.Status = "CHARGEBACK_REQUESTED";
            Check(await svc.ConciliarAsync("evt_disputa", default),
                "Disputa de chargeback autenticada gravada na parcela dois.");
            Check((await ledger.ResumirAsync(reserva.Id, default)).ParcelasEmChargeback==1,
                "Chargeback impede elegibilidade para carteirinha.");

            // Um webhook pode chegar antes do pagamento remoto mudar de estado.
            // O reprocessamento supervisionado so usa GET e nao cria cobranca.
            await CriarEvento("evt_atrasado", "PAYMENT_RECEIVED", "pay_recon_3");
            mock.Id = "pay_recon_3"; mock.Number = 3;
            mock.Value = 33.34m; mock.Status = "PENDING";
            var pendenciasOff = new AsaasParcelasPendenciasService(db, svc, Flags());
            await Reject(() => pendenciasOff.ReprocessarAsync(reserva.Id, default),
                "Replay desligado por padrao, mesmo com webhook Sandbox ativo.");
            var pendencias = new AsaasParcelasPendenciasService(db, svc, Flags(reprocessamento: true));
            var semStatus = await pendencias.ReprocessarAsync(reserva.Id, default);
            Check(semStatus.Analisados == 1 && semStatus.Conciliados == 0 &&
                semStatus.PermaneceramPendentes == 1,
                "Evento fora de ordem fica pendente enquanto Asaas esta PENDING.");
            mock.Status = "RECEIVED";
            var resolvido = await pendencias.ReprocessarAsync(reserva.Id, default);
            Check(resolvido.Analisados == 1 && resolvido.Conciliados == 1 &&
                resolvido.PermaneceramPendentes == 0,
                "Replay supervisionado concilia a parcela apos GET de status RECEIVED.");
            var semRepeticao = await pendencias.ReprocessarAsync(reserva.Id, default);
            Check(semRepeticao.Analisados == 0 && semRepeticao.Conciliados == 0,
                "Segundo replay nao duplica a baixa nem consulta evento processado.");
            Check((await ledger.ResumirAsync(reserva.Id, default)).ValorRecebido == 33.34m &&
                (await db.IntencoesVenda.AsNoTracking().SingleAsync()).Status ==
                    StatusIntencaoVenda.AguardandoPagamento,
                "Replay nao libera a carteirinha com recebimento parcial.");
            var disabled = new AsaasParcelasConciliador(db,
                new AsaasSandboxOperacoesClient(http, Flags(false)), Flags(false));
            await Reject(() => disabled.ConciliarAsync("evt_disputa", default),
                "Flag Asaas desligada bloqueia antes de GET.");
            Check(mock.Posts==0, "Toda conciliacao foi realizada exclusivamente por GET.");
            Check((await db.IntencoesVenda.AsNoTracking().SingleAsync()).Status ==
                StatusIntencaoVenda.AguardandoPagamento && await db.AsaasBaixas.CountAsync()==0,
                "Sem baixa da adesao, contrato ou liberacao de carteirinha.");
            await CriarEvento("evt_nao_financeiro", "PAYMENT_CREATED", "pay_recon_3");
            var naoFinanceiro = await pendencias.ReprocessarAsync(reserva.Id, default);
            Check(naoFinanceiro.Analisados == 1 &&
                naoFinanceiro.Conciliados == 0 && naoFinanceiro.PermaneceramPendentes == 1,
                "Replay ignora evento nao financeiro sem gerar HTTP adicional.");
            var parcialLedger = await db.AsaasParcelas.SingleAsync(x => x.Numero == 3);
            db.AsaasParcelas.Remove(parcialLedger);
            await db.SaveChangesAsync();
            await Reject(() => pendencias.ReprocessarAsync(reserva.Id, default),
                "Replay bloqueia grupo com ledger incompleto antes de consultar Asaas.");
            Console.WriteLine($"Conciliação individual SQL+mock: {checks} verificacoes.");
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }

    private sealed class MockPayment : HttpMessageHandler
    {
        public string Id { get; set; } = "pay_recon_1";
        public string Installment { get; set; } = "ins_recon";
        public int Number { get; set; } = 1;
        public decimal Value { get; set; } = 33.33m;
        public string Customer { get; set; } = "cus_parcelas";
        public string ExternalReference { get; set; } = "";
        public string Status { get; set; } = "PENDING";
        public int Gets { get; private set; }
        public int Posts { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.Method != HttpMethod.Get) { Posts++; throw new InvalidOperationException("HTTP nao autorizado."); }
            Gets++;
            var objectId = Uri.UnescapeDataString(request.RequestUri!.AbsolutePath.Split('/').Last());
            var referencia = ExternalReference;
            if (referencia.Length==0)
            {
                // Nos testes a referencia e fornecida pelo banco em vez de descobrir dados privados.
                referencia = ReferenciaTeste!;
            }
            var result = new { id=Id, installment=Installment, installmentNumber=Number, value=Value,
                customer=Customer, externalReference=referencia, billingType="CREDIT_CARD", status=Status };
            var response = new HttpResponseMessage(HttpStatusCode.OK) {Content =
                new StringContent(JsonSerializer.Serialize(result), Encoding.UTF8,"application/json")};
            return Task.FromResult(response);
        }
        public string? ReferenciaTeste {get;set;}
    }
}
