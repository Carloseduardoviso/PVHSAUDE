using System.Net.Http.Json;
using PVHSAUDE.Application.ViewModels;

namespace Web.Services;

public sealed class MenuCredenciamentoApiClient(HttpClient client)
{
    public async Task<List<MenuCredenciamentoRespostaVm>> ListarAsync(bool somenteAtivos, CancellationToken ct) =>
        await client.GetFromJsonAsync<List<MenuCredenciamentoRespostaVm>>($"api/menus-credenciamento?somenteAtivos={somenteAtivos}", ct) ?? [];

    public async Task CriarAsync(MenuCredenciamentoVm model, CancellationToken ct)
    {
        using var response = await client.PostAsJsonAsync("api/menus-credenciamento", model, ct);
        response.EnsureSuccessStatusCode();
    }

    public async Task AtualizarAsync(MenuCredenciamentoVm model, CancellationToken ct)
    {
        using var response = await client.PutAsJsonAsync($"api/menus-credenciamento/{model.Id}", model, ct);
        response.EnsureSuccessStatusCode();
    }
}
