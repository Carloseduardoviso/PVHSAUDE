using System.Net.Http.Headers;
using System.Text.Json;
using Infra.Data.Base;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Porta HTTP de ensaio para schema EF segregado, sem rota/DI operacional. Aceite
/// somente apos commit do recibo e fila; corpo bruto nunca persistido ou logado.
/// </summary>
public sealed class AsaasProductionIngressEnsaio(IConfiguration config, Func<Context> contexto)
{
    private AsaasProductionRuntimeScope? runtime;
    internal static AsaasProductionIngressEnsaio CriarRuntime(IConfiguration config,Func<Context> contexto,AsaasProductionRuntimeScope runtime)
        => new(config,contexto){runtime=runtime};
    private const string Gate = "IngressSimulationEnabled";
    private const int MaxBytes = 32768;

    public async Task<int> ReceberAsync(HttpRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        AsaasProductionPortScope? scope=null;
        try { if(runtime is null) scope=AsaasProductionPortScope.Exigir(config,Gate); else _=runtime.Revalidar(config); }
        catch (Exception e) when (e is InvalidOperationException or FormatException)
        { return StatusCodes.Status503ServiceUnavailable; }

        if (request.Method != HttpMethods.Post) return StatusCodes.Status405MethodNotAllowed;
        var tokens = request.Headers["asaas-access-token"];
        if (tokens.Count != 1 || !(runtime is null?AsaasProductionWebhookEnsaioStore.TokenValido(tokens[0]):runtime.TokenValido(tokens[0],config)))
            return StatusCodes.Status401Unauthorized;
        if (!MediaTypeHeaderValue.TryParse(request.ContentType, out var contentType) ||
            !string.Equals(contentType.MediaType, "application/json", StringComparison.OrdinalIgnoreCase) ||
            (contentType.CharSet is not null && !string.Equals(contentType.CharSet, "utf-8", StringComparison.OrdinalIgnoreCase)) ||
            contentType.Parameters.Any(p => !string.Equals(p.Name, "charset", StringComparison.OrdinalIgnoreCase)) ||
            contentType.Parameters.Count > 1 || request.Headers.ContainsKey("Content-Encoding"))
            return StatusCodes.Status415UnsupportedMediaType;
        if (request.ContentLength is > MaxBytes) return StatusCodes.Status413PayloadTooLarge;
        if (request.QueryString.HasValue) return StatusCodes.Status400BadRequest;

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct, request.HttpContext.RequestAborted);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        try
        {
            using var buffer = new MemoryStream();
            var chunk = new byte[4096];
            while (true)
            {
                var n = await request.Body.ReadAsync(chunk.AsMemory(), deadline.Token).AsTask().WaitAsync(deadline.Token);
                if (n == 0) break;
                if (buffer.Length + n > MaxBytes) return StatusCodes.Status413PayloadTooLarge;
                buffer.Write(chunk, 0, n);
            }
            if (request.ContentLength is long length && length != buffer.Length)
                return StatusCodes.Status400BadRequest;
            if (buffer.Length == 0) return StatusCodes.Status400BadRequest;
            if(runtime is null) scope!.Revalidar(config,Gate); else _=runtime.Revalidar(config);
            await using var db = contexto();
            var store = runtime is null?AsaasProductionWebhookEnsaioStore.CriarPersistenciaEnsaio(db,scope!.Db,scope.Conta):
                AsaasProductionWebhookEnsaioStore.CriarRuntime(db,runtime,config);
            _ = await store.ReceberEEnfileirarAsync(tokens[0], buffer.ToArray(), deadline.Token);
            // Store so retorna apos commit. Reentrega identica tambem e duravel.
            if(runtime is null) scope!.Revalidar(config,Gate); else _=runtime.Revalidar(config);
            deadline.Token.ThrowIfCancellationRequested();
            return StatusCodes.Status200OK;
        }
        catch (AsaasWebhookIdConflitanteException) { return StatusCodes.Status409Conflict; }
        catch (Exception e) when (e is JsonException or ArgumentException) { return StatusCodes.Status400BadRequest; }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && !request.HttpContext.RequestAborted.IsCancellationRequested)
        { return StatusCodes.Status503ServiceUnavailable; }
        catch (Exception e) when (e is InvalidOperationException or FormatException or SqlException or DbUpdateException or IOException or TimeoutException)
        { return StatusCodes.Status503ServiceUnavailable; }
    }
}