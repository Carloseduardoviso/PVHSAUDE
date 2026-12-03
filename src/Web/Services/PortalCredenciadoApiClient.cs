using PVHSAUDE.Application.ViewModels;
namespace Web.Services;
public sealed class PortalCredenciadoApiClient(HttpClient client)
{
    public async Task<string?> LoginAsync(LoginVm model, CancellationToken ct)
    {
        using var response = await client.PostAsJsonAsync("api/portal-credenciado/login", model, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized) return null;
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<Resposta>(ct))?.Token;
    }
    public async Task<bool> SessaoAsync(CancellationToken ct)
    {
        using var response = await client.GetAsync("api/portal-credenciado/sessao", ct);
        if (response.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden) return false;
        response.EnsureSuccessStatusCode();
        if (response.StatusCode != System.Net.HttpStatusCode.NoContent)
            throw new HttpRequestException("Resposta de sessao inesperada.");
        return true;
    }
    public async Task<string> ValidarAsync(string token, CancellationToken ct)
    {
        using var response = await client.PostAsJsonAsync("api/portal-credenciado/validar", new { token }, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.BadRequest) return "CODIGO_INVALIDO";
        response.EnsureSuccessStatusCode();
        var resultado = (await response.Content.ReadFromJsonAsync<ConsultaResposta>(ct))?.Resultado;
        return resultado is "APTO" or "INAPTO" ? resultado : throw new HttpRequestException("Resposta inválida.");
    }
    private sealed record ConsultaResposta(string Resultado);
    private sealed record Resposta(string Token);
}
