using System.Net;
using System.Text;
using Infra.Data.Base;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Controllers;
using PVHSAUDE.Api.Services;

internal static class AsaasWebhookTests
{
    public static async Task Run()
    {
        static void Check(bool ok, string label)
        {
            if (!ok) throw new Exception("FAIL: " + label);
            Console.WriteLine("PASS: " + label);
        }
        IConfiguration Config(bool enabled, bool webhook, string token) =>
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Asaas:Enabled"] = enabled.ToString(), ["Asaas:Environment"] = "Sandbox",
                ["Asaas:SandboxWebhooksEnabled"] = webhook.ToString(),
                ["Asaas:WebhookAuthToken"] = token
            }).Build();
        var segredo = "webhook-sandbox-pvh-" + Guid.NewGuid().ToString("N");
        var banco = "PVHSAUDE_AsaasWebhookTeste_" + Guid.NewGuid().ToString("N")[..9];
        var opcoes = new DbContextOptionsBuilder<Context>().UseSqlServer(
            "Server=(localdb)\\MSSQLLocalDB;Database=" + banco +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
        await using var db = new Context(opcoes, null!);
        try
        {
            await db.Database.MigrateAsync();
            var caixa = new AsaasWebhookInbox(db, Config(true, true, segredo));
            Check(!caixa.ValidarToken(""), "Token webhook ausente rejeitado");
            Check(!caixa.ValidarToken("token-invalido"), "Token webhook incorreto rejeitado");
            Check(!new AsaasWebhookInbox(db, Config(false, true, segredo)).ValidarToken(segredo),
                "Webhook desativado rejeita chamadas");
            Check(!new AsaasWebhookInbox(db, Config(true, false, segredo)).ValidarToken(segredo),
                "Webhook exige ativacao independente");
            Check(caixa.ValidarToken(segredo), "Token seguro Sandbox autorizado");
            Check(!new AsaasWebhookInbox(db, Config(true, true, segredo)).ValidarToken(segredo + "-invalido"),
                "Token adulterado nao autoriza entrega");
            Check(!new AsaasWebhookInbox(db, new ConfigurationBuilder().AddInMemoryCollection(
                new Dictionary<string, string?> {
                    ["Asaas:Enabled"] = "true", ["Asaas:Environment"] = "Production",
                    ["Asaas:SandboxWebhooksEnabled"] = "true", ["Asaas:WebhookAuthToken"] = segredo
                }).Build()).ValidarToken(segredo), "Webhook Sandbox bloqueia ambiente Production");
            Check(!new AsaasWebhookInbox(db, new ConfigurationBuilder().AddInMemoryCollection(
                new Dictionary<string, string?> {
                    ["Asaas:Enabled"] = "true", ["Asaas:Environment"] = "Sandbox",
                    ["Asaas:SandboxWebhooksEnabled"] = "true", ["Asaas:WebhookAuthToken"] = segredo,
                    ["Asaas:ApiKey"] = segredo
                }).Build()).ValidarToken(segredo), "Webhook nao aceita token igual a chave da API");
            Check(!new AsaasWebhookInbox(db, new ConfigurationBuilder().AddInMemoryCollection(
                new Dictionary<string, string?> {
                    ["Asaas:Enabled"] = "true", ["Asaas:Environment"] = "Sandbox",
                    ["Asaas:SandboxWebhooksEnabled"] = "true", ["Asaas:WebhookAuthToken"] = segredo,
                    ["Asaas:Sandbox:ApiKey"] = segredo
                }).Build()).ValidarToken(segredo),
                "Webhook rejeita token igual ao novo slot da chave Sandbox");
            var eventoId = "evt_" + Guid.NewGuid().ToString("N");
            var payload = "{\"id\":\"" + eventoId + "\",\"event\":\"PAYMENT_RECEIVED\",\"payment\":{\"id\":\"pay_ensaio\"}}";
            async Task<IActionResult> Postar(string? token, string body)
            {
                var context = new DefaultHttpContext();
                context.Request.Headers["asaas-access-token"] = token;
                context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
                var controlador = new AsaasWebhookController(caixa)
                { ControllerContext = new ControllerContext { HttpContext = context } };
                return await controlador.Receber(default);
            }
            Check(await Postar(null, payload) is UnauthorizedResult, "Webhook sem autenticar retorna 401");
            Check(!await db.AsaasEventos.AnyAsync(), "Webhook nao autenticado nao persiste");
            Check(await Postar(segredo, "{quebrado") is BadRequestResult,
                "JSON malformado retorna 400");
            var excessivo = "{\"id\":\"" + new string('a', 34000) + "\"}";
            Check(await Postar(segredo, excessivo) is StatusCodeResult { StatusCode: 413 },
                "Payload acima de 32 KiB recebe 413 mesmo sem Content-Length");
            var payloadProducao = payload.Replace("\"payment\":{", "\"environment\":\"Production\",\"payment\":{");
            Check(await Postar(segredo, payloadProducao) is BadRequestResult,
                "Webhook declara ambiente Production e e rejeitado antes do SQL");
            var pagamentoProducao = payload.Replace("\"pay_ensaio\"", "\"pay_ensaio\",\"environment\":\"Production\"");
            Check(await Postar(segredo, pagamentoProducao) is BadRequestResult,
                "Pagamento de outro ambiente e rejeitado antes do SQL");
            Check(!await db.AsaasEventos.AnyAsync(),
                "Eventos com ambiente divergente nao sao persistidos");
            Check(await Postar(segredo, payload) is OkResult, "Evento autenticado retorna 200");
            Check(await Postar(segredo, payload) is OkResult, "Reentrega de evento retorna 200");
            Check(await db.AsaasEventos.CountAsync() == 1, "Webhook duplicado grava apenas uma vez");
            Check((await db.AsaasEventos.SingleAsync()).ProcessadoEmUtc is null,
                "Inbox nao executa baixa financeira antes da conciliacao");
            var proximo = payload.Replace(eventoId, "evt_" + Guid.NewGuid().ToString("N"));
            Check(await Postar(segredo, proximo) is OkResult && await db.AsaasEventos.CountAsync() == 2,
                "Eventos independentes sao persistidos");
            var concorrente = payload.Replace(eventoId, "evt_" + Guid.NewGuid().ToString("N"));
            var resultados = await Task.WhenAll(Enumerable.Range(0, 3).Select(async _ =>
            {
                await using var paralelo = new Context(opcoes, null!);
                var item = new AsaasWebhookInbox(paralelo, Config(true, true, segredo));
                using var json = System.Text.Json.JsonDocument.Parse(concorrente);
                return await item.ReceberAsync(json.RootElement, default);
            }));
            Check(resultados.Count(x => x) == 1 && await db.AsaasEventos.CountAsync() == 3,
                "Requisicoes simultaneas persistem um unico evento por id");
            Check(await Postar(segredo, "{\"id\":\"evt_falso\",\"event\":\"INVALID\",\"payment\":{\"id\":\"pay_ensaio\"}}")
                is BadRequestResult, "Eventos nao financeiros sao rejeitados");
            Console.WriteLine("PASS: SQL temporario confirmou webhook autenticado e idempotente");
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}
