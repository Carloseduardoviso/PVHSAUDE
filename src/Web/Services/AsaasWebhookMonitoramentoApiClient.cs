using System.Net;
using System.Net.Http.Json;

namespace Web.Services;

/// <summary>Cliente somente leitura dos metadados operacionais do Asaas Sandbox.</summary>
public sealed class AsaasWebhookMonitoramentoApiClient(HttpClient http)
{
    public async Task<AsaasWebhookMonitoramentoWebVm?> ConsultarAsync(
        string? estado, int pagina, CancellationToken ct)
    {
        var caminho = "api/integracoes/asaas/admin/webhooks/monitoramento?pagina=" + pagina +
            (estado is null ? "" : "&estado=" + Uri.EscapeDataString(estado));
        using var resposta = await http.GetAsync(caminho, ct);
        if (resposta.StatusCode == HttpStatusCode.ServiceUnavailable) return null;
        resposta.EnsureSuccessStatusCode();
        return await resposta.Content.ReadFromJsonAsync<AsaasWebhookMonitoramentoWebVm>(ct);
    }
}

public sealed record AsaasWebhookMonitoramentoWebItemVm(
    string EventoId, string Tipo, string Categoria, string Estado,
    int Tentativas, DateTime EnfileiradoEmUtc, DateTime AtualizadoEmUtc,
    string? Decisao, DateTime? DecididoEmUtc);

public sealed record AsaasWebhookMonitoramentoWebVm(
    int Pendentes, int Reservados, int Concluidos, int FalhasDefinitivas,
    int ReservasVencidas, int Auditados, string? Estado, int Pagina,
    bool TemProximaPagina, IReadOnlyList<AsaasWebhookMonitoramentoWebItemVm> Eventos);
