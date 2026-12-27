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
    private const string Gate = "IngressSimulationEnabled";
    private const int MaxBytes = 32768;

    public async Task<int> ReceberAsync(HttpRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        AsaasProductionPortScope scope;
        try { scope = AsaasProductionPortScope.Exigir(config, Gate); }
        catch (Exception e) when (e is InvalidOperationException or FormatException)
        { return StatusCodes.Status503ServiceUnavailable; }

        if (request.Method != HttpMethods.Post) return StatusCodes.Status405MethodNotAllowed;
        var tokens = request.Headers["asaas-access-token"];
        if (tokens.Count != 1 || !AsaasProductionWebhookEnsaioStore.TokenValido(tokens[0]))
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
            scope.Revalidar(config, Gate);
            await using var db = contexto();
            var store = AsaasProductionWebhookEnsaioStore.CriarPersistenciaEnsaio(db, scope.Db, scope.Conta);
            _ = await store.ReceberEEnfileirarAsync(tokens[0], buffer.ToArray(), deadline.Token);
            // Store so retorna apos commit. Reentrega identica tambem e duravel.
            scope.Revalidar(config, Gate);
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