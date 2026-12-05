using System.Threading.RateLimiting;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using PVHSAUDE.Api.Controllers;
using PVHSAUDE.Api.Services;

var allowed = args.Contains("--listen", StringComparer.Ordinal);
var prepare = args.Contains("--prepare-db", StringComparer.Ordinal);
if (!allowed && !prepare)
{
    Console.WriteLine("Use --prepare-db para criar somente o LocalDB isolado, ou --listen para iniciar o receptor.");
    Console.WriteLine("Receptor permanece desligado sem comando explicito.");
    return;
}
if (allowed && prepare) throw new InvalidOperationException("Nao combinar preparacao do banco e abertura do receptor.");

const string database = "PVHSAUDE_AsaasWebhook_RecepcaoIsolada_Conta02";
const string loopback = "http://127.0.0.1:5089";
const string connection = "Server=(localdb)\\MSSQLLocalDB;Database=" + database +
    ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20";

var secrets = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "PVHSAUDE", "AsaasSandbox", "webhook-receiver.token");
if (!File.Exists(secrets))
    throw new InvalidOperationException("Token isolado ausente; execute o script Configurar-Webhook-Asaas-Homologacao.ps1.");
var token = (await File.ReadAllTextAsync(secrets)).Trim();
if (token.Length is < 32 or > 255 || token.Any(char.IsWhiteSpace))
    throw new InvalidOperationException("Token de homologacao invalido.");
var flags = new Dictionary<string, string?>
{
    ["Asaas:Enabled"] = "true",
    ["Asaas:Environment"] = "Sandbox",
    ["Asaas:SandboxWebhooksEnabled"] = "true",
    ["Asaas:SandboxWritesEnabled"] = "false",
    ["Asaas:SandboxWorkerEnabled"] = "false",
    ["Asaas:SandboxFinancialPostingEnabled"] = "false",
    ["Asaas:WebhookAuthToken"] = token
};
var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls(loopback);
builder.Configuration.AddInMemoryCollection(flags);
builder.Services.AddDbContext<Context>(opts => opts.UseSqlServer(connection));
builder.Services.AddScoped(sp => new Context(
    sp.GetRequiredService<DbContextOptions<Context>>(), null!));
builder.Services.AddScoped<AsaasWebhookInbox>();
builder.Services.AddControllers().AddApplicationPart(typeof(AsaasWebhookController).Assembly);
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("asaas-webhook", _ => RateLimitPartition.GetFixedWindowLimiter(
        "asaas-webhook-isolated", _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 20,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));
});
var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<Context>();
    if (prepare)
    {
        if (await db.Database.CanConnectAsync())
            throw new InvalidOperationException("Banco de homologacao ja existe; preparo recusado para evitar alteracoes.");
        await db.Database.MigrateAsync();
        Console.WriteLine("Banco exclusivo de webhook criado e migrado. Receptor permanece desligado.");
        return;
    }
    var pending = await db.Database.GetPendingMigrationsAsync();
    if (pending.Any())
        throw new InvalidOperationException("Banco isolado requer migrations. Execute o script de preparacao; receptor nao inicia.");
    if (!await db.Database.CanConnectAsync())
        throw new InvalidOperationException("Banco LocalDB exclusivo nao esta acessivel.");
}
app.UseRateLimiter();
app.MapControllers();
app.MapGet("/health", () => Results.Ok(new {status = "sandbox-only", financeiro = "disabled"}));
Console.WriteLine("Webhook Asaas Sandbox isolado. Apenas loopback 127.0.0.1:5089.");
Console.WriteLine("Nao expoe endpoint publico, nao baixa financeiro, nao inicia API principal.");
await app.RunAsync();
