using System.Security.Cryptography;
using System.Text;
using Infra.Data.Base;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Controllers;
using PVHSAUDE.Api.Services;

internal static class AsaasWebhookRecepcaoGenericaTests
{
    public static async Task Run()
    {
        static void Check(bool ok, string description)
        {
            if (!ok) throw new Exception("FAIL: " + description);
            Console.WriteLine("PASS: " + description);
        }

        var database = "PVHSAUDE_AsaasGenericaTeste_" + Guid.NewGuid().ToString("N")[..8];
        var options = new DbContextOptionsBuilder<Context>().UseSqlServer(
            "Server=(localdb)\\MSSQLLocalDB;Database=" + database +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
        var token = "asaas-sandbox-token-" + Guid.NewGuid().ToString("N");
        var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>
        {
            ["Asaas:Enabled"]="true", ["Asaas:Environment"]="Sandbox",
            ["Asaas:SandboxWebhooksEnabled"]="true", ["Asaas:Sandbox:AllEventsInboxEnabled"]="true",
            ["Asaas:WebhookAuthToken"]=token,
            ["Asaas:Sandbox:WebhookInboxEncryptionKey"]=key
        }).Build();
        var badConfig = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>
        {
            ["Asaas:Enabled"]="false", ["Asaas:Environment"]="Production",
            ["Asaas:SandboxWebhooksEnabled"]="true", ["Asaas:Sandbox:AllEventsInboxEnabled"]="true",
            ["Asaas:WebhookAuthToken"]=token,
            ["Asaas:Sandbox:WebhookInboxEncryptionKey"]=key
        }).Build();

        await using var db = new Context(options, null!);
        try
        {
            await db.Database.MigrateAsync();
            var generic = new AsaasWebhookRecepcaoGenerica(db, config);
            var legacy = new AsaasWebhookInbox(db, config);
            Check(generic.Requisitada && generic.Habilitado, "Recepcao generica opt-in Sandbox");
            Check(!new AsaasWebhookRecepcaoGenerica(db, badConfig).Habilitado,
                "Producao bloqueada para recepcao generica");
            Check(!legacy.ValidarToken("token-invalido"), "Token invalido bloqueado");
            var id = "evt_" + Guid.NewGuid().ToString("N");
            var body = "{\"id\":\"" + id + "\",\"event\":\"SUBSCRIPTION_CREATED\",\"environment\":\"Sandbox\",\"subscription\":{\"name\":\"PII-MARCADOR-NUNCA-EM-PLANO\"}}";

            async Task<IActionResult> Post(string? secret, string text, AsaasWebhookRecepcaoGenerica? service = null)
            {
                var context = new DefaultHttpContext();
                if (secret is not null) context.Request.Headers["asaas-access-token"] = secret;
                context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(text));
                var controller = new AsaasWebhookController(legacy, service ?? generic)
                { ControllerContext = new ControllerContext { HttpContext = context } };
                return await controller.Receber(default);
            }
            Check(await Post(null, body) is UnauthorizedResult, "Sem token retorna 401");
            Check(await Post("invalid", body) is UnauthorizedResult, "Token incorreto retorna 401");
            Check(!await db.AsaasEventosRecepcao.AnyAsync(), "Rejeitados nao escrevem SQL");
            Check(await Post(token, "{invalid") is BadRequestResult, "JSON malformado retorna 400");
            Check(await Post(token, body.Replace("Sandbox","Production")) is BadRequestResult,
                "Payload Production bloqueado antes do SQL");
            Check(await Post(token, new string('x', 33000)) is StatusCodeResult { StatusCode: 413 },
                "Body grande bloqueado");
            Check(await Post(token, body) is OkResult, "Evento autenticado persistido");
            Check(await Post(token, body) is OkResult, "Duplicata identica retorna 200");
            Check(await db.AsaasEventosRecepcao.CountAsync() == 1, "Idempotencia de recebimento");
            var stored = await db.AsaasEventosRecepcao.AsNoTracking().SingleAsync();
            Check(stored.EventoId == id && stored.Categoria == "Subscription" &&
                stored.ProcessadoEmUtc is null, "Evento separado e nao processado");
            Check(!stored.PayloadCifrado.Contains("PII-MARCADOR", StringComparison.Ordinal) &&
                stored.PayloadHash.Length == 64 &&
                stored.PayloadHash.All(Uri.IsHexDigit),
                "Dados confidenciais cifrados e hash registrado");
            var reordered = "{ \"event\":\"SUBSCRIPTION_CREATED\", \"subscription\": {\"name\":\"PII-MARCADOR-NUNCA-EM-PLANO\"}, \"environment\":\"Sandbox\", \"id\":\"" + id + "\"}";
            Check(await Post(token, reordered) is OkResult,
                "Reentrega equivalente com ordem e espacos diferentes retorna 200");
            Check(await db.AsaasEventosRecepcao.CountAsync() == 1,
                "Reentrega equivalente nao cria nova linha");
            Check(await Post(token, body.Replace("\"environment\":\"Sandbox\"",
                "\"environment\":\"Sandbox\",\"environment\":\"Sandbox\"")) is BadRequestResult,
                "Chave JSON repetida rejeitada mesmo quando o valor coincide");
            Check(await Post(token, body.Replace("\"name\":\"PII-MARCADOR-NUNCA-EM-PLANO\"",
                "\"name\":\"PII-MARCADOR-NUNCA-EM-PLANO\",\"name\":\"PII-MARCADOR-NUNCA-EM-PLANO\"")) is BadRequestResult,
                "Chave duplicada em objeto aninhado rejeitada");
            Check(await Post(token, body.Replace("SUBSCRIPTION_CREATED", "SUBSCRIPTION_DELETED"))
                is ConflictResult, "Mesmo id com tipo de evento divergente retorna 409");
            Check(await Post(token, body.Replace("PII-MARCADOR", "OUTRO-CONTEUDO")) is ConflictResult,
                "Mesmo ID com payload divergente retorna 409");
            Check(await db.AsaasEventosRecepcao.CountAsync() == 1, "Conflito nao cria duplicatas");
            var futureBody = body.Replace(id, "evt_" + Guid.NewGuid().ToString("N"))
                .Replace("SUBSCRIPTION_CREATED", "FUTURE_EVENT_2027");
            Check(await Post(token, futureBody) is OkResult &&
                await db.AsaasEventosRecepcao.CountAsync() == 2 &&
                await db.AsaasEventosRecepcao.AnyAsync(x => x.Categoria == "Unknown"),
                "Evento futuro desconhecido armazenado sem processar");
            // Seis instancias com DbContext independente tentam inserir simultaneamente.
            // O SQL Server e a autoridade final para a unicidade do EventoId.
            var parallelId = "evt_" + Guid.NewGuid().ToString("N");
            var concurrentBody = "{\"id\":\"" + parallelId +
                "\",\"event\":\"TRANSFER_DONE\",\"environment\":\"Sandbox\"}";
            using (var concurrentDoc = System.Text.Json.JsonDocument.Parse(concurrentBody))
            {
                var tasks = Enumerable.Range(0, 6).Select(async _ =>
                {
                    await using var independent = new Context(options, null!);
                    return await new AsaasWebhookRecepcaoGenerica(independent, config)
                        .ReceberAsync(concurrentDoc.RootElement, default);
                });
                var inserts = await Task.WhenAll(tasks);
                Check(inserts.Count(x => x) == 1 &&
                    await db.AsaasEventosRecepcao.CountAsync(x => x.EventoId == parallelId) == 1,
                    "Seis entregas concorrentes criam uma unica linha SQL");
                Check(await db.AsaasEventosRecepcao.CountAsync() == 3,
                    "Concorrencia nao cria eventos adicionais");
            }
            Check(await db.AsaasEventos.CountAsync() == 0, "Inbox financeira legada nao alterada");
            Check(await Post(token, body, new AsaasWebhookRecepcaoGenerica(db, badConfig))
                is StatusCodeResult { StatusCode: 503 }, "Habilitacao invalida nao cai no handler legado");
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}
