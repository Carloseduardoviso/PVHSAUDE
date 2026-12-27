using System.Net;
using System.Text;
using System.Text.Json;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class AsaasWorkerTests
{
    private static void Check(bool ok, string description)
    {
        if (!ok) throw new Exception("FAIL: " + description);
        Console.WriteLine("PASS: " + description);
    }

    public static async Task Run()
    {
        var banco = "PVHSAUDE_Worker_" + Guid.NewGuid().ToString("N")[..9];
        var options = new DbContextOptionsBuilder<Context>().UseSqlServer(
            "Server=(localdb)\\MSSQLLocalDB;Database=" + banco +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
        await using var db = new Context(options, null!);
        try
        {
            await db.Database.MigrateAsync();
            await AsaasSandboxFinanceiroStrictTests.Mark(db);
            Check(db.Database.GetDbConnection().Database == banco, "Worker usa banco temporario isolado");
            var plano = new Plano("Plano worker", null, 50m, Periodicidade.Mensal, null);
            var pedido = new IntencaoVenda("Solicitante teste", "teste@example.invalid", "69999999999",
                "52998224725", plano.Id, plano.Nome, plano.Valor, 0, "Endereco teste", "[]");
            var cliente = new AsaasClienteVinculo(null, pedido.Id);
            cliente.VincularCliente("cus_worker");
            var cobranca = new AsaasCobrancaVinculo(Guid.NewGuid(), null, pedido.Id,
                pedido.ValorTotal, DateTime.UtcNow.Date.AddDays(5), "PIX");
            cobranca.MarcarResultadoIncerto();
            cobranca.VincularCobranca("pay_worker");
            var evento = new AsaasEventoWebhook("evt_worker_confirmacao", "PAYMENT_RECEIVED", "pay_worker");
            var duplicado = new AsaasEventoWebhook("evt_worker_confirmacao2", "PAYMENT_CONFIRMED", "pay_worker");
            var estorno = new AsaasEventoWebhook("evt_worker_estorno", "PAYMENT_REFUNDED", "pay_worker");
            db.AddRange(plano, pedido, cliente, cobranca, evento);
            await db.SaveChangesAsync();
            var handler = new RespostasAsaas(cobranca.ReferenciaExterna, pedido.ValorTotal);
            using var http = new HttpClient(handler);
            IConfiguration Config(bool ativo) => AsaasSandboxFinanceiroStrictTests.Config(
                new Dictionary<string, string?> {
                    ["Asaas:Enabled"] = "true", ["Asaas:Environment"] = "Sandbox",

                    ["Asaas:SandboxWebhooksEnabled"] = "true",
                    ["Asaas:SandboxFinancialPostingEnabled"] = "true",
                    ["Asaas:SandboxWorkerEnabled"] = ativo.ToString()
                });
            using var ligado = new ServiceCollection()
                .AddLogging()
                .AddSingleton(options)
                .AddScoped(_ => new Context(options, null!))
                .AddSingleton(Config(true))
                .AddSingleton(new AsaasSandboxOperacoesClient(http, Config(true)))
                .AddScoped<AsaasWebhookConciliador>()
                .AddScoped<AsaasBaixaFinanceiraService>()
                .BuildServiceProvider();
            using var desligado = new ServiceCollection()
                .AddLogging().AddSingleton(options)
                .AddScoped(_ => new Context(options, null!))
                .AddSingleton(Config(false))
                .AddSingleton(new AsaasSandboxOperacoesClient(http, Config(false)))
                .AddScoped<AsaasWebhookConciliador>()
                .AddScoped<AsaasBaixaFinanceiraService>()
                .BuildServiceProvider();
            var inativo = new AsaasSandboxConciliacaoWorker(
                desligado.GetRequiredService<IServiceScopeFactory>(), Config(false),
                NullLogger<AsaasSandboxConciliacaoWorker>.Instance);
            var ativo = new AsaasSandboxConciliacaoWorker(
                ligado.GetRequiredService<IServiceScopeFactory>(), Config(true),
                NullLogger<AsaasSandboxConciliacaoWorker>.Instance);

            Check(await inativo.ProcessarLoteAsync(default) == 0 &&
                handler.Requisicoes == 0 && await db.AsaasBaixas.CountAsync() == 0,
                "Worker sem opt-in nao altera banco ou envia HTTP");

            handler.Status = "PENDING";
            Check(await ativo.ProcessarLoteAsync(default) == 0 &&
                (await db.AsaasEventos.AsNoTracking().SingleAsync()).ProcessadoEmUtc is null &&
                await db.AsaasBaixas.CountAsync() == 0,
                "Evento de recebimento nao e conciliado enquanto cobranca esta pendente");
            handler.Status = "RECEIVED";
            Check(await ativo.ProcessarLoteAsync(default) == 1 &&
                await db.AsaasBaixas.CountAsync() == 1 &&
                (await db.IntencoesVenda.AsNoTracking().SingleAsync()).Status ==
                    StatusIntencaoVenda.PagamentoEfetuado,
                "Worker aplica baixa e atualiza solicitacao apos consulta autenticada");
            Check(await ativo.ProcessarLoteAsync(default) == 0 &&
                await db.AsaasBaixas.CountAsync() == 1,
                "Reprocessamento nao duplica baixa");

            db.AsaasEventos.Add(duplicado);
            await db.SaveChangesAsync();
            Check(await ativo.ProcessarLoteAsync(default) == 0 &&
                await db.AsaasBaixas.CountAsync() == 1,
                "Segundo evento de confirmacao nao gera outra baixa");

            // Muitos eventos antigos ja conciliados nao podem bloquear o estorno novo.
            for (var i = 0; i < 65; i++)
            {
                var antigo = new AsaasEventoWebhook($"evt_worker_antigo_{i:D3}",
                    "PAYMENT_CONFIRMED", "pay_worker");
                antigo.ConfirmarProcessamento();
                db.AsaasEventos.Add(antigo);
            }
            db.AsaasEventos.Add(estorno);
            await db.SaveChangesAsync();
            handler.Status = "REFUNDED";
            Check(await ativo.ProcessarLoteAsync(default) == 1,
                "Worker executa estorno conciliado");
            Check((await db.AsaasBaixas.AsNoTracking().SingleAsync()).EstornadoEmUtc.HasValue &&
                (await db.IntencoesVenda.AsNoTracking().SingleAsync()).Status ==
                    StatusIntencaoVenda.AguardandoPagamento,
                "Estorno reabre solicitacao e preserva livro financeiro");
            Check(await ativo.ProcessarLoteAsync(default) == 0 &&
                await db.AsaasBaixas.CountAsync() == 1, "Estorno repetido nao altera baixa");
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }

    private sealed class RespostasAsaas(string referencia, decimal valor) : HttpMessageHandler
    {
        public int Requisicoes { get; private set; }
        public string Status { get; set; } = "RECEIVED";
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (AsaasSandboxFinanceiroStrictTests.IsAccount(request)) return Task.FromResult(AsaasSandboxFinanceiroStrictTests.AccountResponse());
            Requisicoes++;
            var json = AsaasSandboxFinanceiroStrictTests.List(AsaasSandboxFinanceiroStrictTests.Payment(
                "pay_worker",referencia,Status,valor,"cus_worker"));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new StringContent(json, Encoding.UTF8, "application/json") });
        }
    }
}
