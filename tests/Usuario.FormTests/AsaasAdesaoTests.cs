using System.Net;
using System.Text;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class AsaasAdesaoTests
{
    public static async Task Run()
    {
        static void Check(bool ok, string nome)
        {
            if (!ok) throw new Exception("FAIL: " + nome);
            Console.WriteLine("PASS: " + nome);
        }

        var nomeBanco = "PVHSAUDE_AsaasAdesao_" + Guid.NewGuid().ToString("N")[..9];
        var opcoes = new DbContextOptionsBuilder<Context>().UseSqlServer(
            "Server=(localdb)\\MSSQLLocalDB;Database=" + nomeBanco +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
        await using var db = new Context(opcoes, null!);
        try
        {
            await db.Database.MigrateAsync();
            Check(db.Database.GetDbConnection().Database == nomeBanco, "Adesao usa banco temporario exclusivo");

            var plano = new Plano("Plano adesao", null, 79.90m, Periodicidade.Mensal, null);
            var intencao = new IntencaoVenda("Pessoa Teste", "pessoa@example.invalid", "69999999999",
                "00000000000", plano.Id, plano.Nome, plano.Valor, 1, "Endereco teste", "Dependente teste");
            var cliente = new AsaasClienteVinculo(null, intencao.Id);
            cliente.VincularCliente("cus_adesao");
            var cobranca = new AsaasCobrancaVinculo(Guid.NewGuid(), null, intencao.Id,
                intencao.ValorTotal, new DateTime(2027, 1, 15), "PIX");
            cobranca.MarcarResultadoIncerto();
            cobranca.VincularCobranca("pay_adesao");
            var evento = new AsaasEventoWebhook("evt_adesao", "PAYMENT_RECEIVED", "pay_adesao");
            evento.ConfirmarProcessamento();
            var repetido = new AsaasEventoWebhook("evt_adesao_repetido", "PAYMENT_CONFIRMED", "pay_adesao");
            repetido.ConfirmarProcessamento();
            var estorno = new AsaasEventoWebhook("evt_adesao_estorno", "PAYMENT_REFUNDED", "pay_adesao");
            estorno.ConfirmarProcessamento();

            db.AddRange(plano, intencao, cliente, cobranca, evento, repetido, estorno);
            await db.SaveChangesAsync();
            Check((await db.IntencoesVenda.AsNoTracking().SingleAsync()).Status ==
                StatusIntencaoVenda.AguardandoPagamento, "Nova intencao inicia aguardando pagamento");

            IConfiguration Config(bool habilitado) => new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Asaas:Enabled"] = "true",
                    ["Asaas:Environment"] = "Sandbox",
                    ["Asaas:SandboxWebhooksEnabled"] = "true",
                    ["Asaas:SandboxFinancialPostingEnabled"] = habilitado.ToString(),
                    ["Asaas:ApiKey"] = "simulada"
                }).Build();

            var fake = new FakeHandler();
            using var http = new HttpClient(fake);
            var api = new AsaasSandboxOperacoesClient(http, Config(true));
            await using var contexto = new Context(opcoes, null!);
            var servico = new AsaasBaixaFinanceiraService(contexto, api, Config(true));
            var desabilitado = new AsaasBaixaFinanceiraService(contexto, api, Config(false));
            try
            {
                await desabilitado.AplicarAsync(evento.EventoId, default);
                throw new Exception("FAIL: opt-in obrigatorio");
            }
            catch (InvalidOperationException) { Console.WriteLine("PASS: Sem opt-in nao muda contratacao"); }
            Check(fake.Requisicoes == 0 && (await db.IntencoesVenda.AsNoTracking().SingleAsync()).Status ==
                StatusIntencaoVenda.AguardandoPagamento, "Opt-in desligado preserva banco e nao faz HTTP");

            void Responder(string status, decimal? valor = null, string customer = "cus_adesao") =>
                fake.Enqueue("{\"data\":[{\"id\":\"pay_adesao\",\"externalReference\":\"" +
                    cobranca.ReferenciaExterna + "\",\"status\":\"" + status +
                    "\",\"value\":" + (valor ?? intencao.ValorTotal).ToString(System.Globalization.CultureInfo.InvariantCulture) +
                    ",\"customer\":\"" + customer + "\"}],\"hasMore\":false}");

            Responder("PENDING");
            Check(!await servico.AplicarAsync(evento.EventoId, default) &&
                (await db.IntencoesVenda.AsNoTracking().SingleAsync()).Status == StatusIntencaoVenda.AguardandoPagamento,
                "Pagamento pendente nao altera status");
            Responder("RECEIVED", 1m);
            Check(!await servico.AplicarAsync(evento.EventoId, default) &&
                (await db.IntencoesVenda.AsNoTracking().SingleAsync()).Status == StatusIntencaoVenda.AguardandoPagamento,
                "Valor incorreto nao atualiza contratacao");
            Responder("RECEIVED", null, "cus_outra_pessoa");
            Check(!await servico.AplicarAsync(evento.EventoId, default) &&
                (await db.IntencoesVenda.AsNoTracking().SingleAsync()).Status == StatusIntencaoVenda.AguardandoPagamento,
                "Pagador divergente nao altera solicitacao");

            Responder("RECEIVED");
            Check(await servico.AplicarAsync(evento.EventoId, default),
                "Pagamento Asaas confirmado processa contratacao");
            db.ChangeTracker.Clear();
            Check((await db.IntencoesVenda.AsNoTracking().SingleAsync()).Status == StatusIntencaoVenda.PagamentoEfetuado &&
                (await db.AsaasBaixas.AsNoTracking().SingleAsync()).IntencaoVendaId == intencao.Id,
                "Status e baixa Asaas foram persistidos juntos");
            Check(await db.Beneficiarios.CountAsync() == 0 && await db.Dependentes.CountAsync() == 0,
                "Pagamento nao emite carteirinha nem cria beneficiario sem conferencia cadastral");

            Responder("CONFIRMED");
            Check(!await servico.AplicarAsync(repetido.EventoId, default) &&
                await db.AsaasBaixas.CountAsync() == 1,
                "Evento repetido nao duplica contratacao ou baixa");

            Responder("REFUNDED");
            Check(await servico.AplicarAsync(estorno.EventoId, default),
                "Estorno Asaas reverte solicitacao para aguardando pagamento");
            db.ChangeTracker.Clear();
            Check((await db.IntencoesVenda.AsNoTracking().SingleAsync()).Status == StatusIntencaoVenda.AguardandoPagamento &&
                (await db.AsaasBaixas.AsNoTracking().SingleAsync()).EstornadoEmUtc.HasValue,
                "Estorno e reversao de status sao atomicos");
            Responder("REFUNDED");
            Check(!await servico.AplicarAsync(estorno.EventoId, default) &&
                await db.AsaasBaixas.CountAsync() == 1,
                "Estorno repetido nao altera historico");
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Queue<string> _respostas = new();
        public int Requisicoes { get; private set; }
        public void Enqueue(string json) => _respostas.Enqueue(json);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requisicoes++;
            if (!_respostas.TryDequeue(out var resposta))
                throw new InvalidOperationException("Requisicao HTTP Asaas nao esperada");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(resposta, Encoding.UTF8, "application/json")
            });
        }
    }
}
