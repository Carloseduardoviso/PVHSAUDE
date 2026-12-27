using Microsoft.AspNetCore.DataProtection;
using AutoMapper.Extensions.ExpressionMapping;
using Infra.Data.Base;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PVHSAUDE.Api.Configs;
using PVHSAUDE.Api.Middleware;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Application.AppService;
using PVHSAUDE.Application.AutoMapper;
using PVHSAUDE.Application.Interface;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Infra.Helper.Settings;
using PVHSAUDE.Infra.Ioc;
using Microsoft.AspNetCore.HttpOverrides;
using System.Net;
using System.Threading.RateLimiting;


// The local preparation diagnostic is dispatched before host construction,
// configuration discovery, SQL identity checks, migrations or service startup.
if (AsaasProductionPreflightCli.Solicitado(args))
{
    Environment.ExitCode=AsaasProductionPreflightCli.Executar(args,Console.Out);
    return;
}

var builder = WebApplication.CreateBuilder(args);
// Validacao sem chamadas externas: nao iniciar API com ambientes Asaas misturados.
if (builder.Configuration.GetSection("Asaas").Exists())
{
    AsaasEnvironmentPolicy.Validate(builder.Configuration);
    // Fail-closed ANTES de Database.MigrateAsync: impedir mistura de contas/bancos.
    await AsaasDatabaseGuard.VerificarAsync(builder.Configuration);
}
var pastaAuditoria = builder.Configuration["AuditoriaSeguranca:Diretorio"];
if (string.IsNullOrWhiteSpace(pastaAuditoria))
    pastaAuditoria = Path.Combine(builder.Environment.ContentRootPath, "logs", "seguranca");
// RetencaoDias=0 preserva todos os registros ate existir uma politica aprovada.
var retencaoAuditoria = builder.Configuration.GetValue<int>("AuditoriaSeguranca:RetencaoDias");
builder.Logging.AddProvider(new AuditoriaArquivoLoggerProvider(pastaAuditoria, retencaoAuditoria));

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownProxies.Add(IPAddress.Parse("172.29.0.3"));
});

builder.Services.AddDbContext<Context>(options => options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddOptions<JwtSetting>().BindConfiguration(JwtSetting.Config).ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddScoped<IAppJwtService, AppJwtService>();

builder.Services.AddAutoMapper(config =>
{
    config.AddExpressionMapping();
}, typeof(AutoMapperConfig));

builder.Services.AddControllers(options => options.Filters.Add<MenuApiFilter>());
builder.Services.AddScoped<IPasswordHasher<Usuario>, PasswordHasher<Usuario>>();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    options.AddPolicy("asaas-webhook", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 120, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddAuthenticationConfig();
builder.Services.AddInfrastructure();
builder.Services.AddApplicationServices();
builder.Services.AddScoped<IImagemStorage, ImagemStorage>();
builder.Services.Configure<EmailOptions>(builder.Configuration.GetSection(EmailOptions.Section));
builder.Services.AddSingleton<IEmailSender, EmailSender>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<LimiteLoginBeneficiario>();
builder.Services.AddScoped<IConfirmacaoAcessoBeneficiario, ConfirmacaoAcessoBeneficiario>();
builder.Services.AddScoped<IRecuperacaoSenhaBeneficiario, RecuperacaoSenhaBeneficiarioService>();
builder.Services.AddScoped<IAlteracaoSenhaBeneficiario, AlteracaoSenhaBeneficiarioService>();
builder.Services.AddHostedService<EmailReminderWorker>();

builder.Services.AddConfigRatesLimiter();
builder.Services.AddHttpContextAccessor();
builder.Services.AddHttpClient();
// Meta Cloud API apenas para homologacao explicita com numero de teste e destinatario autorizado.
// Nao substitui IMensageriaWhatsApp (registrada com MensageriaWhatsAppDesabilitada).
builder.Services.AddHttpClient<MetaWhatsAppCloudApiClient>(client => client.Timeout = TimeSpan.FromSeconds(15))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
// Cliente de leitura Sandbox: sem chave/opt-in, nenhuma requisicao externa e permitida.
// IProvedorCobrancaExterna continua desabilitado ate existir controle de duplicidade persistente.
builder.Services.AddHttpClient<AsaasSandboxConsultaClient>(client => client.Timeout = TimeSpan.FromSeconds(20))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
// Escritas permanecem desativadas por padrao e nao possuem rotas publicas.
// O dispatcher transacional sera a unica via para uso deste cliente futuramente.
builder.Services.AddHttpClient<AsaasSandboxOperacoesClient>(client => client.Timeout = TimeSpan.FromSeconds(20))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
// Diagnostico Production somente leitura. Nenhum controller/worker consome este cliente.
builder.Services.AddHttpClient<AsaasProductionConsultaClient>(client => client.Timeout = TimeSpan.FromSeconds(20))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
    { AllowAutoRedirect = false, UseCookies = false, UseProxy = false })
    .RemoveAllLoggers();
// Sem endpoint, job ou agendamento: apenas infraestrutura interna para homologacao.
builder.Services.AddScoped<AsaasCobrancaReservaStore>();
builder.Services.AddScoped<AsaasCobrancaOrquestrador>();
builder.Services.AddScoped<AsaasParcelamentoOrquestrador>();
builder.Services.AddScoped<AsaasCheckoutParceladoPublicoService>();
// Checkout interno sem rota publica, com opcoes Sandbox desabilitadas por padrao.
builder.Services.AddScoped<AsaasAdesaoCheckoutService>();
// Endpoints publicos habilitados somente com opt-in exclusivo do Sandbox.
builder.Services.AddScoped<AsaasCheckoutPublicoService>();
builder.Services.AddScoped<AsaasWebhookInbox>();
// Inbox generica separada; inativa ate opt-in Sandbox + chave de cifragem.
builder.Services.AddScoped<AsaasWebhookRecepcaoGenerica>();
// Apenas armazenamento e reserva interna; nenhum worker financeiro habilitado.
builder.Services.AddScoped<AsaasWebhookFilaStore>();
// Revisao humana isolada de webhooks Sandbox. Sem worker ou ativacao automatica.
builder.Services.AddScoped<AsaasWebhookInspecaoSupervisionada>();
builder.Services.AddScoped<AsaasWebhookDecisaoSupervisionadaService>();
// Ponte de parcelas: administrativo supervisionado e desligado por padrao.
builder.Services.AddScoped<AsaasWebhookParcelasPonteSupervisionada>();
builder.Services.AddScoped<AsaasWebhookParcelasDecisaoSupervisionada>();
builder.Services.AddScoped<AsaasParcelasConciliador>();
builder.Services.AddScoped<AsaasParcelasPendenciasService>();
builder.Services.AddScoped<AsaasParcelasControleService>();
builder.Services.AddScoped<AsaasParcelasPainelConsultaService>();
builder.Services.AddScoped<AsaasParcelasElegibilidadeService>();
builder.Services.AddScoped<AsaasParcelasRiscoCarteirinhaService>();
builder.Services.AddScoped<AsaasParcelasVencimentosService>();
// Painel de monitoramento de metadados Sandbox; leitura apenas, sob opt-in.
builder.Services.AddScoped<AsaasWebhookMonitoramentoService>();
// Conciliador interno apenas para homologacao; sem worker ou rota publica.
builder.Services.AddScoped<AsaasWebhookConciliador>();
// Livro de baixas Sandbox, sem endpoint publico, worker ou alteracao do financeiro manual.
builder.Services.AddScoped<AsaasBaixaFinanceiraService>();
// Consulta administrativa local, somente leitura, filtrada por beneficiario.
builder.Services.AddScoped<AsaasConsultaAdministrativaService>();
// Area autenticada: historico financeiro restrito ao titular/dependente do JWT.
builder.Services.AddScoped<FinanceiroBeneficiarioConsultaService>();
// Segunda via exclusiva de cobrancas ja existentes. GET + opt-in Sandbox independente.
builder.Services.AddScoped<AsaasSegundaViaBeneficiarioService>();
// Checkout mensalidade: opt-in Sandbox separado, nao habilita writes por padrao.
builder.Services.AddScoped<AsaasMensalidadeCheckoutService>();
builder.Services.AddScoped<AsaasAssinaturaRecorrenciaPreviaService>();
builder.Services.AddScoped<AsaasAssinaturaReservaService>();
// Worker Sandbox com opt-in independente; inativo se nao houver chave/flags.
builder.Services.AddHostedService<AsaasSandboxConciliacaoWorker>();
// Production consome somente servico protegido; worker jamais registrado enquanto NO-GO.
builder.Services.AddScoped<AsaasProductionRuntimeService>();
if (AsaasProductionRuntimeWorker.Habilitado(builder.Configuration)) builder.Services.AddHostedService<AsaasProductionRuntimeWorker>();
builder.Services.AddMemoryCache();

builder.Services.AddDataProtection();
var keyDirectory = builder.Configuration["DataProtection:KeyDirectory"];
if (!string.IsNullOrWhiteSpace(keyDirectory))
{
    if (!Path.IsPathFullyQualified(keyDirectory))
        throw new InvalidOperationException("DataProtection:KeyDirectory must be an absolute path.");
    var keys = new DirectoryInfo(keyDirectory);
    keys.Create();
    var protection = builder.Services.AddDataProtection()
        .SetApplicationName("PVHSAUDE.Api")
        .PersistKeysToFileSystem(keys);
    if (OperatingSystem.IsWindows())
        protection.ProtectKeysWithDpapi();
    else
        throw new InvalidOperationException("Persistent keys require an explicitly configured encryption provider on this platform.");
}
builder.Services.AddScoped<PVHSAUDE.Api.Services.CarteirinhaToken>();
var app = builder.Build();
if (AsaasMigrationGate.PodeMigrarAutomaticamente(builder.Configuration))
{
    using var migrationScope = app.Services.CreateScope();
    await migrationScope.ServiceProvider.GetRequiredService<Context>().Database.MigrateAsync();
}
// Quando Asaas ativo, esquema SQL e marcador devem ser provisionados em janela
// separada. A validacao AsaasDatabaseGuard ja ocorreu antes deste ponto.
if (args.Contains("--criar-administrador"))
{
    await AdministradorInicial.CriarAsync(app.Services);
    return;
}

if (!app.Environment.IsProduction())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseForwardedHeaders();
if (!app.Environment.IsDevelopment()) app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseMetricsAuthMiddleware();

app.UseRouting();
app.UseMiddleware<AuditoriaSegurancaMiddleware>();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.UseValidateTokenForgotPasswordMiddleware();

app.MapControllers();

app.MapGet("/health", () => Results.Ok()).AllowAnonymous();

app.Run();
