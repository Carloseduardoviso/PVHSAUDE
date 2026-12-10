using System.Net;
using System.Net.Http.Json;
using PVHSAUDE.Application.AppService;
using PVHSAUDE.Application.ViewModels;

namespace Web.Services;

public sealed record CriarContaCredenciadoWebVm(Guid CredenciadoId, string Nome, string Email, string Senha);

public sealed class AcessoCredenciadoApiClient(HttpClient http)
{
    public Task<List<AcessoCredenciadoVm>> ListarAsync(Guid credenciadoId, CancellationToken ct) =>
        http.GetFromJsonAsync<List<AcessoCredenciadoVm>>($"api/acesso-credenciado/contas/{credenciadoId}", ct)!;

    public async Task CriarAsync(CriarContaCredenciadoWebVm model, CancellationToken ct)
    {
        using var response = await http.PostAsJsonAsync("api/acesso-credenciado/contas", model, ct);
        if (response.StatusCode == HttpStatusCode.Conflict)
            throw new InvalidOperationException("Este e-mail já está vinculado a outro usuário.");
        response.EnsureSuccessStatusCode();
    }

    public async Task AlterarStatusAsync(Guid usuarioId, bool ativo, CancellationToken ct)
    {
        using var response = await http.PostAsync($"api/acesso-credenciado/contas/{usuarioId}/{(ativo ? "ativar" : "bloquear")}", null, ct);
        response.EnsureSuccessStatusCode();
    }
}
