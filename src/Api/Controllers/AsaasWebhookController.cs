using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PVHSAUDE.Api.Services;

namespace PVHSAUDE.Api.Controllers;

/// <summary>Inbox de eventos financeiros Sandbox; nenhuma baixa e realizada aqui.</summary>
[ApiController, Route("api/integracoes/asaas/webhook"), AllowAnonymous]
public sealed class AsaasWebhookController(AsaasWebhookInbox inbox) : ControllerBase
{
    [HttpPost, EnableRateLimiting("asaas-webhook")]
    [RequestSizeLimit(32768)]
    public async Task<IActionResult> Receber(CancellationToken ct)
    {
        if (!inbox.ValidarToken(Request.Headers["asaas-access-token"].ToString()))
            return Unauthorized();
        // Limite explicito tambem em invocacoes diretas do controller, alem do Kestrel.
        if (Request.ContentLength is > 32768) return StatusCode(StatusCodes.Status413PayloadTooLarge);
        JsonDocument documento;
        try
        {
            // Limita a leitura mesmo com Transfer-Encoding: chunked e sem Content-Length.
            var options = new JsonDocumentOptions { MaxDepth = 32 };
            using var buffer = new MemoryStream();
            var bytes = new byte[4096];
            int total = 0;
            while (true)
            {
                int lidos = await Request.Body.ReadAsync(bytes.AsMemory(), ct);
                if (lidos == 0) break;
                total += lidos;
                if (total > 32768) return StatusCode(StatusCodes.Status413PayloadTooLarge);
                buffer.Write(bytes, 0, lidos);
            }
            buffer.Position = 0;
            documento = await JsonDocument.ParseAsync(buffer, options, ct);
        }
        catch (JsonException) { return BadRequest(); }
        catch (IOException) { return StatusCode(StatusCodes.Status413PayloadTooLarge); }
        using (documento)
        {
            try
            {
                await inbox.ReceberAsync(documento.RootElement, ct);
                // Eventos duplicados tambem sao reconhecidos sem reprocessamento.
                return Ok();
            }
            catch (ArgumentException) { return BadRequest(); }
        }
    }
}
