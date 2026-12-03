using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Logging;
using PVHSAUDE.Api.Middleware;
using System.Security.Claims;

public static class AuditoriaSegurancaTests
{
    public static async Task Run()
    {
        var logger = new Captura();
        var ator = Guid.NewGuid();
        var alvo = Guid.NewGuid();
        var ctx = new DefaultHttpContext();
        ctx.User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, ator.ToString()) }, "test"));
        ctx.Request.RouteValues["usuarioId"] = alvo.ToString();
        ctx.Request.QueryString = new QueryString("?cpf=12345678901&senha=segredo123");
        ctx.Request.Headers.Authorization = "Bearer token-secreto";
        ctx.SetEndpoint(new Endpoint(_ => Task.CompletedTask, new EndpointMetadataCollection(new ControllerActionDescriptor { ControllerName = "AcessoBeneficiario", ActionName = "Bloquear" }), "teste"));
        void Check(bool ok, string msg) { if (!ok) throw new Exception(msg); Console.WriteLine("PASS: auditoria - " + msg); }
        await new AuditoriaSegurancaMiddleware(c => { c.Response.StatusCode = 204; return Task.CompletedTask; }, logger).InvokeAsync(ctx);
        var registro = logger.Registros.Single();
        Check(registro.Level == LogLevel.Information && registro.Msg.Contains("204"), "sucesso registrado");
        Check(registro.Msg.Contains(ator.ToString()) && registro.Msg.Contains(alvo.ToString()), "ator e alvo registrados");
        Check(!registro.Msg.Contains("12345678901") && !registro.Msg.Contains("segredo123") && !registro.Msg.Contains("token-secreto"), "dados confidenciais ausentes");
        await new AuditoriaSegurancaMiddleware(c => { c.Response.StatusCode = 429; return Task.CompletedTask; }, logger).InvokeAsync(ctx);
        Check(logger.Registros.Last().Level == LogLevel.Warning && logger.Registros.Last().Msg.Contains("429"), "limite registrado como alerta");
        try { await new AuditoriaSegurancaMiddleware(_ => throw new InvalidOperationException("segredo123"), logger).InvokeAsync(ctx); throw new Exception("falha esperada"); }
        catch (InvalidOperationException) { }
        Check(logger.Registros.Last().Msg.Contains("500") && !logger.Registros.Last().Msg.Contains("segredo123"), "falha sem mensagem confidencial");
        var total = logger.Registros.Count;
        await new AuditoriaSegurancaMiddleware(_ => Task.CompletedTask, logger).InvokeAsync(new DefaultHttpContext());
        Check(logger.Registros.Count == total, "rotas fora do escopo ignoradas");
    }
    private sealed class Captura : ILogger<AuditoriaSegurancaMiddleware>
    {
        public List<(LogLevel Level, string Msg)> Registros { get; } = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? ex, Func<TState, Exception?, string> formatter) => Registros.Add((level, formatter(state, ex)));
    }
}
