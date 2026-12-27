using System.Net;
using System.Net.Http.Json;
using Web.Models;
using PVHSAUDE.Domain.Enuns;

namespace Web.Services;

public class IntencaoVendaApiClient(HttpClient http)
{
    public async Task CriarAsync(IntencaoVendaEntradaVm vm, CancellationToken ct) { using var r = await http.PostAsJsonAsync("api/intencoes-venda", vm, ct); r.EnsureSuccessStatusCode(); }

    public sealed record CheckoutCriado(string Token, DateTime ExpiraEmUtc);
    public sealed record CheckoutSituacao(string Status, decimal Valor, string? UrlPagamento,
        string? Meio = null, string? PixCopiaCola = null, string? PixQrCodeBase64 = null,
        string? LinhaDigitavel = null, int QuantidadeParcelas = 1, decimal? ValorOriginal = null,string? AmbienteAsaas=null);
    private const string CheckoutEndpoint = "api/integracoes/asaas/checkout-publico/";
    private sealed record CheckoutDisponibilidade(bool Habilitado,string? AmbienteAsaas);
    public sealed record OpcaoParcela(int Quantidade, decimal ValorTotal, decimal ValorParcela,
        decimal ValorUltimaParcela, decimal Acrescimo, decimal PercentualAcrescimo,
        string ResponsavelTaxas, decimal ValorJuros = 0m, decimal ValorTarifas = 0m,
        decimal PercentualTarifa = 0m, decimal TarifaFixa = 0m);
    public sealed record CotacaoParcelamento(Guid PlanoId, decimal ValorBase,
        IReadOnlyList<OpcaoParcela> Opcoes, bool ApenasCotacao, bool EmissaoParceladaDisponivel,
        string? VersaoPolitica = null);
    public Task<CotacaoParcelamento?> CotarParcelamentoAsync(Guid planoId, CancellationToken ct) =>
        http.GetFromJsonAsync<CotacaoParcelamento>(
            CheckoutEndpoint + "parcelamento/opcoes?planoId=" + Uri.EscapeDataString(planoId.ToString("D")), ct);

    public async Task<bool> CheckoutDisponivelAsync(CancellationToken ct,string ambiente="Sandbox")
    {
        var resultado = await http.GetFromJsonAsync<CheckoutDisponibilidade>(
            CheckoutEndpoint + "disponibilidade", ct);
        return resultado?.Habilitado == true && AsaasCheckoutUiPolicy.MesmoAmbiente(ambiente,resultado.AmbienteAsaas);
    }

    private async Task<T> EnviarCheckoutAsync<T>(string url, string token, HttpMethod metodo, object? corpo, CancellationToken ct,string ambiente)
    {
        using var request = new HttpRequestMessage(metodo, CheckoutEndpoint + url);
        if(!AsaasCheckoutUiPolicy.MesmoAmbiente(ambiente,ambiente))throw new ArgumentException("Ambiente checkout invalido.");
        request.Headers.Add("X-Checkout-Token", token);
        request.Headers.Add("X-Checkout-Environment",ambiente);
        if (corpo is not null) request.Content = JsonContent.Create(corpo);
        using var resposta = await http.SendAsync(request, ct);
        resposta.EnsureSuccessStatusCode();
        return await resposta.Content.ReadFromJsonAsync<T>(cancellationToken: ct)
            ?? throw new HttpRequestException("Resposta do checkout nao encontrada.");
    }
    public Task<CheckoutCriado> CriarCheckoutAsync(string token, IntencaoVendaEntradaVm pedido, CancellationToken ct,string ambiente="Sandbox") =>
        EnviarCheckoutAsync<CheckoutCriado>("solicitacoes", token, HttpMethod.Post, pedido, ct,ambiente);
    public Task<CheckoutSituacao> ConsultarCheckoutAsync(string token, CancellationToken ct,string ambiente="Sandbox") =>
        EnviarCheckoutAsync<CheckoutSituacao>("solicitacoes", token, HttpMethod.Get, null, ct,ambiente);
    public Task<CheckoutSituacao> EmitirCheckoutAsync(string token, string meio, CancellationToken ct,
        int quantidadeParcelas = 1, decimal? valorTotalAceito = null,
        string? versaoPoliticaAceita = null,string ambiente="Sandbox") =>
        EnviarCheckoutAsync<CheckoutSituacao>("cobrancas", token, HttpMethod.Post,
            new { meio, quantidadeParcelas, valorTotalAceito, versaoPoliticaAceita }, ct,ambiente);
    public async Task<List<IntencaoVendaVm>> ListarAsync(CancellationToken ct) => await http.GetFromJsonAsync<List<IntencaoVendaVm>>("api/intencoes-venda", ct) ?? [];
    public async Task AtualizarStatusAsync(Guid id, StatusIntencaoVenda status, CancellationToken ct) { using var r = await http.PutAsJsonAsync($"api/intencoes-venda/{id}/status", status, ct); r.EnsureSuccessStatusCode(); }
    public async Task SuspenderNotificacaoAsync(Guid id, CancellationToken ct) { using var r = await http.PatchAsync($"api/intencoes-venda/{id}/suspender-notificacao", null, ct); r.EnsureSuccessStatusCode(); }
}
