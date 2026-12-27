using System.Net;
using System.Text;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class AsaasBaixaTests
{
    public static async Task Run()
    {
        static void Check(bool ok, string descricao)
        {
            if (!ok) throw new Exception("FAIL: " + descricao);
            Console.WriteLine("PASS: " + descricao);
        }
        var nome = "PVHSAUDE_AsaasBaixa_" + Guid.NewGuid().ToString("N")[..9];
        var options = new DbContextOptionsBuilder<Context>().UseSqlServer(
            "Server=(localdb)\\MSSQLLocalDB;Database=" + nome +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
        await using var db = new Context(options, null!);
        try
        {
            await db.Database.MigrateAsync();
            await AsaasSandboxFinanceiroStrictTests.Mark(db);
            Check(db.Database.GetDbConnection().Database == nome, "Baixa utiliza banco de testes exclusivo");

            var hoje = new DateTime(2026, 12, 5);
            var plano = new Plano("Plano teste baixa", null, 69.90m, Periodicidade.Mensal, null);
            var pessoa = new Beneficiario("Beneficiario teste", "00000000000",
                new DateTime(1990, 1, 1), plano.Id, hoje, hoje.AddYears(1));
            var contrato = new Contrato("BAIXA-" + Guid.NewGuid().ToString("N")[..10],
                pessoa.Id, plano.Id, 69.90m, Periodicidade.Mensal, hoje, hoje.AddMonths(1));
            var parcela = new Mensalidade(contrato, 1);
            var cliente = new AsaasClienteVinculo(pessoa.Id, null);
            cliente.VincularCliente("cus_baixa");
            var cobranca = new AsaasCobrancaVinculo(Guid.NewGuid(), parcela.Id, null,
                69.90m, parcela.DataVencimento, "PIX");
            cobranca.MarcarResultadoIncerto();
            cobranca.VincularCobranca("pay_baixa");
            var confirmado = new AsaasEventoWebhook("evt_baixa", "PAYMENT_RECEIVED", "pay_baixa");
            confirmado.ConfirmarProcessamento();
            var repetido = new AsaasEventoWebhook("evt_baixa_repetido", "PAYMENT_CONFIRMED", "pay_baixa");
            repetido.ConfirmarProcessamento();
            var estorno = new AsaasEventoWebhook("evt_estorno", "PAYMENT_REFUNDED", "pay_baixa");
            estorno.ConfirmarProcessamento();
            var estornoEmAndamento = new AsaasEventoWebhook(
                "evt_estorno_pendente", "PAYMENT_REFUND_IN_PROGRESS", "pay_baixa");
            estornoEmAndamento.ConfirmarProcessamento();
            db.AddRange(plano, pessoa, contrato, parcela, cliente, cobranca, confirmado,
                repetido, estorno, estornoEmAndamento);
            await db.SaveChangesAsync();

            IConfiguration Config(bool escrita) => AsaasSandboxFinanceiroStrictTests.Config(new Dictionary<string, string?>
                {
                    ["Asaas:Enabled"] = "true",
                    ["Asaas:Environment"] = "Sandbox",
                    ["Asaas:SandboxWebhooksEnabled"] = "true",
                    ["Asaas:SandboxFinancialPostingEnabled"] = escrita.ToString()
                });
            var falso = new FakeHandler();
            using var http = new HttpClient(falso);
            var api = new AsaasSandboxOperacoesClient(http, Config(true));
            await using var contexto = new Context(options, null!);
            var servico = new AsaasBaixaFinanceiraService(contexto, api, Config(true));
            var bloqueado = new AsaasBaixaFinanceiraService(contexto, api, Config(false));
            try
            {
                await bloqueado.AplicarAsync(confirmado.EventoId, default);
                throw new Exception("FAIL: Bloqueio do Sandbox");
            }
            catch (InvalidOperationException) { Console.WriteLine("PASS: Escrita de baixa exige opt-in"); }
            Check(falso.Chamadas == 0, "Operacao bloqueada nao acessa o Asaas");

            void Responder(string status, decimal valor = 69.90m, string customer = "cus_baixa",
                string meio = "PIX") =>
                falso.Enqueue(AsaasSandboxFinanceiroStrictTests.List(AsaasSandboxFinanceiroStrictTests.Payment(
                    "pay_baixa",cobranca.ReferenciaExterna,status,valor,customer,meio)));

            Responder("PENDING");
            Check(!await servico.AplicarAsync(confirmado.EventoId, default),
                "Pendente nao contabiliza como pagamento");
            Responder("RECEIVED", 1m);
            Check(!await servico.AplicarAsync(confirmado.EventoId, default),
                "Valor divergente nao gera baixa");
            Responder("RECEIVED", 69.90m, "cus_invalido");
            Check(!await servico.AplicarAsync(confirmado.EventoId, default),
                "Pagador divergente nao gera baixa");
            Responder("RECEIVED", meio: "CREDIT_CARD");
            Check(!await servico.AplicarAsync(confirmado.EventoId, default),
                "Baixa financeira bloqueia cobranca com modalidade remota divergente");
            var valid = AsaasSandboxFinanceiroStrictTests.List(AsaasSandboxFinanceiroStrictTests.Payment(
                "pay_baixa",cobranca.ReferenciaExterna,"RECEIVED",69.90m,"cus_baixa"));
            falso.Enqueue(valid.Replace("\"hasMore\":false,",""));
            Check(!await servico.AplicarAsync(confirmado.EventoId,default) && await db.AsaasBaixas.CountAsync() == 0,
                "Listagem financeira incompleta nao baixa");
            falso.Enqueue(valid.Replace(",\"billingType\":\"PIX\"",""));
            Check(!await servico.AplicarAsync(confirmado.EventoId,default) && await db.AsaasBaixas.CountAsync() == 0,
                "Meio ausente nao baixa");
            Responder("RECEIVED");
            Check(await servico.AplicarAsync(confirmado.EventoId, default),
                "Confirmacao gera baixa unica");
            Check(await db.AsaasBaixas.AsNoTracking().CountAsync() == 1 &&
                (await db.AsaasBaixas.AsNoTracking().SingleAsync()).Valor == 69.90m,
                "Livro financeiro registra valor integral e referencia");
            Check(await db.Pagamentos.AsNoTracking().CountAsync() == 0,
                "Historico manual nao recebe usuario ficticio");
            var mens = await db.Mensalidades.AsNoTracking().SingleAsync();
            var recebimentos = await db.AsaasBaixas.AsNoTracking().ToListAsync();
            var total = PVHSAUDE.Domain.Services.RegraFinanceira.Avaliar(mens, [], hoje.AddMonths(2), recebimentos);
            Check(total.Recebido == 69.90m && total.Saldo == 0 && total.Situacao == StatusPagamento.Pago,
                "Financeiro oficial inclui baixa Asaas e quita mensalidade");
            var operador = Guid.NewGuid();
            var manualExcedente = new Pagamento(mens, 1m, hoje, "PIX", operador, new DateTimeOffset(hoje, TimeSpan.Zero));
            try
            {
                PVHSAUDE.Domain.Services.RegraFinanceira.ValidarNovoPagamento(mens, [], manualExcedente.Valor, hoje, recebimentos);
                throw new Exception("FAIL: Saldo ja quitado");
            }
            catch (InvalidOperationException) { Console.WriteLine("PASS: Pagamento manual excedente bloqueado pelo saldo Asaas"); }

            Responder("CONFIRMED");
            Check(!await servico.AplicarAsync(repetido.EventoId, default),
                "Segunda confirmacao nao duplica a baixa");
            Check(await db.AsaasBaixas.AsNoTracking().CountAsync() == 1,
                "Um unico registro por cobranca externa");
            Responder("REFUND_REQUESTED");
            Check(!await servico.AplicarAsync(estornoEmAndamento.EventoId, default),
                "Estorno solicitado e pendente nao reabre saldo");
            Check((await db.AsaasBaixas.AsNoTracking().SingleAsync()).EstornadoEmUtc is null,
                "Baixa original preservada ate estorno realmente concluido");
            Responder("REFUND_REQUESTED");
            Check(!await servico.AplicarAsync(estorno.EventoId, default),
                "Evento de estorno nao basta enquanto status remoto esta pendente");
            Responder("REFUNDED");
            Check(await servico.AplicarAsync(estorno.EventoId, default),
                "Estorno altera a baixa original sem apagar historico");
            Check((await db.AsaasBaixas.AsNoTracking().SingleAsync()).EstornadoEmUtc is not null,
                "Livro mantem data de estorno");
            Responder("REFUNDED");
            Check(!await servico.AplicarAsync(estorno.EventoId, default),
                "Reentrega de estorno nao altera historico");
            Check(await db.AsaasBaixas.AsNoTracking().CountAsync() == 1,
                "Estorno nao cria lancamento duplicado");
            var estornados = await db.AsaasBaixas.AsNoTracking().ToListAsync();
            var reaberto = PVHSAUDE.Domain.Services.RegraFinanceira.Avaliar(mens, [], hoje.AddMonths(2), estornados);
            Check(reaberto.Recebido == 0 && reaberto.Saldo == 69.90m &&
                reaberto.Situacao == StatusPagamento.Vencido,
                "Estorno Asaas reabre saldo e inadimplencia oficial");
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }

    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Queue<string> _resultados = new();
        public int Chamadas { get; private set; }
        public void Enqueue(string json) => _resultados.Enqueue(json);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (AsaasSandboxFinanceiroStrictTests.IsAccount(request)) return Task.FromResult(AsaasSandboxFinanceiroStrictTests.AccountResponse());
            Chamadas++;
            if (!_resultados.TryDequeue(out var json))
                throw new InvalidOperationException("HTTP Asaas inesperado.");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
        }
    }
}
