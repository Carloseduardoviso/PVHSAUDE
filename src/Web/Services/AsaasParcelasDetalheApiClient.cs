using System.Net;
using System.Net.Http.Json;

namespace Web.Services;

/// <summary>
/// Consulta exclusivamente GET de parcelas financeiras do Sandbox.
/// Repassa os mesmos controles de autenticacao do cliente de API Web.
/// </summary>
public sealed class AsaasParcelasDetalheApiClient(HttpClient http)
{
    public async Task<AsaasParcelasDetalheWebVm?> ConsultarAsync(
        Guid vinculoId, CancellationToken ct)
    {
        if (vinculoId == Guid.Empty) throw new ArgumentException("Vinculo invalido.");
        using var response = await http.GetAsync(
            "api/integracoes/asaas/admin/parcelas/" + vinculoId.ToString("D"), ct);
        if (response.StatusCode == HttpStatusCode.ServiceUnavailable) return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<AsaasParcelasDetalheWebVm>(ct);
    }
}
public sealed record AsaasParcelaDetalheWebVm(
    int Numero, decimal Valor, string Estado, DateTime CriadoEmUtc,
    DateTime? ConfirmadoEmUtc, DateTime? EstornadoEmUtc, DateTime? ChargebackEmUtc);
public sealed record AsaasParcelasDetalheWebVm(
    Guid VinculoId, int QuantidadeParcelas, decimal ValorOriginal, decimal ValorTotal,
    string EstadoCobranca, int ParcelasRegistradas, int ParcelasRecebidas,
    decimal ValorRecebido, int ParcelasEstornadas, int ParcelasEmChargeback,
    bool TodasRecebidas, bool LedgerCompleto,
    IReadOnlyList<AsaasParcelaDetalheWebVm> Parcelas);
