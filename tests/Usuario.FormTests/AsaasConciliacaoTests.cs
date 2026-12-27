using System.Net;
using System.Text;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class AsaasConciliacaoTests
{
    public static async Task Run()
    {
        static void Check(bool ok, string descricao)
        {
            if (!ok) throw new Exception("FAIL: " + descricao);
            Console.WriteLine("PASS: " + descricao);
        }
        var nomeBanco = "PVHSAUDE_AsaasConciliacao_" + Guid.NewGuid().ToString("N")[..9];
        var opcoes = new DbContextOptionsBuilder<Context>().UseSqlServer(
            "Server=(localdb)\\MSSQLLocalDB;Database=" + nomeBanco +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
        await using var db = new Context(opcoes, null!);
        try
        {
            await db.Database.MigrateAsync();
            await AsaasSandboxFinanceiroStrictTests.Mark(db);
            Check(db.Database.GetDbConnection().Database == nomeBanco, "Conciliacao usa banco isolado");

            var data = new DateTime(2026, 12, 5);
            var plano = new Plano("Plano conciliacao", null, 49.90m, Periodicidade.Mensal, null);
            var beneficiario = new Beneficiario("Beneficiario teste", "00000000000",
                new DateTime(1990, 1, 1), plano.Id, data, data.AddYears(1));
            var contrato = new Contrato("CONCILIACAO-" + Guid.NewGuid().ToString("N")[..8],
                beneficiario.Id, plano.Id, 49.90m, Periodicidade.Mensal, data, data.AddMonths(1));
            var parcela = new Mensalidade(contrato, 1);
            var vinculoCliente = new AsaasClienteVinculo(beneficiario.Id, null);
            vinculoCliente.VincularCliente("cus_conciliacao");
            var vinculoCobranca = new AsaasCobrancaVinculo(Guid.NewGuid(), parcela.Id, null,
                49.90m, parcela.DataVencimento, "PIX");
            vinculoCobranca.MarcarResultadoIncerto();
            vinculoCobranca.VincularCobranca("pay_conciliacao");
            var evento = new AsaasEventoWebhook("evt_conciliacao", "PAYMENT_RECEIVED", "pay_conciliacao");
            db.AddRange(plano, beneficiario, contrato, parcela, vinculoCliente, vinculoCobranca, evento);
            await db.SaveChangesAsync();

            var config = AsaasSandboxFinanceiroStrictTests.Config(new Dictionary<string,string?>
            {
                ["Asaas:Enabled"] = "true", ["Asaas:Environment"] = "Sandbox",
                ["Asaas:SandboxWebhooksEnabled"] = "true"
            });
            var bloqueado = new ConfigurationBuilder().AddInMemoryCollection(
                new Dictionary<string,string?>()).Build();
            var fake = new FakeHandler();
            using var http = new HttpClient(fake);
            var cliente = new AsaasSandboxOperacoesClient(http, config);
            await using var contexto = new Context(opcoes, null!);
            var conciliador = new AsaasWebhookConciliador(contexto, cliente, config);
            try
            {
                await new AsaasWebhookConciliador(contexto, cliente, bloqueado)
                    .ConciliarAsync(evento.EventoId, default);
                throw new Exception("FAIL: Conciliacao inativa");
            }
            catch (InvalidOperationException) { Console.WriteLine("PASS: Conciliacao inativa bloqueada"); }
            Check(fake.Requests == 0, "Conciliacao desabilitada nao chama API");

            void Responder(decimal valor, string pagador, string cobrancaId = "pay_conciliacao",
                string meio = "PIX", string status = "RECEIVED") =>
                fake.Enqueue(AsaasSandboxFinanceiroStrictTests.List(AsaasSandboxFinanceiroStrictTests.Payment(
                    cobrancaId, vinculoCobranca.ReferenciaExterna, status, valor, pagador, meio)));

            Responder(1m, "cus_conciliacao");
            Check(!await conciliador.ConciliarAsync(evento.EventoId, default),
                "Valor divergente nao confirma evento");
            Check((await db.AsaasEventos.AsNoTracking().SingleAsync()).ProcessadoEmUtc is null,
                "Evento divergente permanece pendente");

            Responder(49.90m, "cus_estranho");
            Check(!await conciliador.ConciliarAsync(evento.EventoId, default),
                "Cliente desconhecido nao confirma evento");

            Responder(49.90m, "cus_conciliacao", "pay_diferente");
            Check(!await conciliador.ConciliarAsync(evento.EventoId, default),
                "Identificador remoto diferente nao confirma evento");

            Responder(49.90m, "cus_conciliacao", meio: "BOLETO");
            Check(!await conciliador.ConciliarAsync(evento.EventoId, default),
                "Conciliacao de webhook rejeita meio Asaas divergente da reserva");
            Check(!AsaasEventoFinanceiroPolicy.Conciliavel("PAYMENT_RECEIVED", "CONFIRMED"),
                "Recebimento informado por webhook nao pode usar status apenas confirmado");
            Check(!AsaasEventoFinanceiroPolicy.Conciliavel("PAYMENT_CONFIRMED", "PENDING"),
                "Confirmacao nao aceita cobranca pendente");
            Check(AsaasEventoFinanceiroPolicy.Conciliavel("PAYMENT_CONFIRMED", "CONFIRMED"),
                "Confirmacao Asaas aceita cobranca confirmada");
            Check(AsaasEventoFinanceiroPolicy.Conciliavel("PAYMENT_RECEIVED", "RECEIVED"),
                "Recebimento Asaas aceita cobranca recebida");
            Check(!AsaasEventoFinanceiroPolicy.PodeBaixar("PAYMENT_REFUND_IN_PROGRESS", "REFUND_REQUESTED"),
                "Estorno em andamento nao reverte baixa");
            Check(AsaasEventoFinanceiroPolicy.PodeBaixar("PAYMENT_REFUNDED", "REFUNDED"),
                "Estorno concluido permite baixa reversa");
            Responder(49.90m, "cus_conciliacao", status: "PENDING");
            Check(!await conciliador.ConciliarAsync(evento.EventoId, default),
                "GET autenticado pendente nao concilia webhook de recebimento");
            Responder(49.90m, "cus_conciliacao", status: "CONFIRMED");
            Check(!await conciliador.ConciliarAsync(evento.EventoId, default),
                "GET apenas confirmado nao concilia evento PAYMENT_RECEIVED");
            Check((await db.AsaasEventos.AsNoTracking().SingleAsync()).ProcessadoEmUtc is null,
                "Webhook continua reprocessavel ate status remoto compativel");
            var validPayment = AsaasSandboxFinanceiroStrictTests.Payment("pay_conciliacao",vinculoCobranca.ReferenciaExterna,"RECEIVED",49.90m,"cus_conciliacao");
            fake.Enqueue(AsaasSandboxFinanceiroStrictTests.List(validPayment).Replace(",\"billingType\":\"PIX\"",""));
            Check(!await conciliador.ConciliarAsync(evento.EventoId,default), "GET financeiro sem meio nao concilia");
            fake.Enqueue(AsaasSandboxFinanceiroStrictTests.List(validPayment).Replace("\"deleted\":false","\"deleted\":true"));
            Check(!await conciliador.ConciliarAsync(evento.EventoId,default), "GET financeiro excluido nao concilia");
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.AsaasAmbienteBanco SET ContaAsaasIdentidade={Guid.NewGuid()} WHERE Id=1");
            try { _ = await conciliador.ConciliarAsync(evento.EventoId,default); throw new Exception("FAIL: marcador deveria bloquear"); }
            catch (InvalidOperationException) { Console.WriteLine("PASS: Marcador divergente bloqueia GET financeiro"); }
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.AsaasAmbienteBanco SET ContaAsaasIdentidade={AsaasSandboxFinanceiroStrictTests.AccountIdentity} WHERE Id=1");
            fake.AfterPayment = async () => { await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.AsaasAmbienteBanco SET ContaAsaasIdentidade={Guid.NewGuid()} WHERE Id=1"); };
            Responder(49.90m,"cus_conciliacao");
            try { _ = await conciliador.ConciliarAsync(evento.EventoId,default); throw new Exception("FAIL: marcador alterado apos GET"); }
            catch (InvalidOperationException) { Console.WriteLine("PASS: Marcador alterado apos GET bloqueia transacao"); }
            fake.AfterPayment = null;
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.AsaasAmbienteBanco SET ContaAsaasIdentidade={AsaasSandboxFinanceiroStrictTests.AccountIdentity} WHERE Id=1");
            Responder(49.90m,"cus_conciliacao");
            var stale = new AsaasSandboxOperacoesClient(http,config,new AsaasSandboxFinanceiroStrictTests.AgingClock());
            try { _ = await new AsaasWebhookConciliador(contexto,stale,config).ConciliarAsync(evento.EventoId,default); throw new Exception("FAIL: observacao expirada deveria bloquear"); }
            catch (InvalidOperationException) { Console.WriteLine("PASS: Recibo envelhecido apos GET bloqueia transacao"); }
            Check((await db.AsaasEventos.AsNoTracking().SingleAsync()).ProcessadoEmUtc is null,
                "Drift marcador e expiracao preservam evento pendente");
            var original = (await db.AsaasCobrancas.AsNoTracking().SingleAsync()).AtualizadoEmUtc;
            fake.AfterPayment = async () => { await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.AsaasCobrancaVinculo SET AtualizadoEmUtc=DATEADD(SECOND,1,AtualizadoEmUtc) WHERE Id={vinculoCobranca.Id}"); };
            Responder(49.90m,"cus_conciliacao");
            Check(!await conciliador.ConciliarAsync(evento.EventoId,default), "Snapshot local alterado durante GET nao concilia");
            fake.AfterPayment = null;
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.AsaasCobrancaVinculo SET AtualizadoEmUtc={original} WHERE Id={vinculoCobranca.Id}");
            Responder(49.90m, "cus_conciliacao");
            Check(await conciliador.ConciliarAsync(evento.EventoId, default),
                "Evento valido conciliado com API e SQL");
            Check((await db.AsaasEventos.AsNoTracking().SingleAsync()).ProcessadoEmUtc is not null,
                "Conciliacao registra data de processamento");
            Check(await db.Pagamentos.CountAsync() == 0,
                "Conciliacao nao registra baixa financeira sem origem auditavel");
            Check(!await conciliador.ConciliarAsync(evento.EventoId, default),
                "Evento conciliado nao e processado novamente");
            Check(fake.Requests == 12, "Evento repetido nao consulta novamente o Asaas");
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }

    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Queue<string> _responses = new();
        public int Requests { get; private set; }
        public Func<Task>? AfterPayment { get; set; }
        public void Enqueue(string value) => _responses.Enqueue(value);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            if (AsaasSandboxFinanceiroStrictTests.IsAccount(request)) return AsaasSandboxFinanceiroStrictTests.AccountResponse();
            Requests++;
            if (AfterPayment is not null) await AfterPayment();
            if (!_responses.TryDequeue(out var result))
                throw new InvalidOperationException("HTTP nao previsto no teste.");
            return AsaasSandboxFinanceiroStrictTests.Reply(result);
        }
    }
}
