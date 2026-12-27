using System.Net;
using System.Text;
using Web.Services;

internal static class AsaasCheckoutDisponibilidadeTests
{
    private static void Check(bool condicao, string descricao)
    {
        if (!condicao) throw new Exception("FAIL: " + descricao);
        Console.WriteLine("PASS: " + descricao);
    }

    public static async Task Run()
    {
        var fake = new RespostaDisponibilidade();
        using var http = new HttpClient(fake) { BaseAddress = new Uri("https://api-local.invalid/") };
        var client = new IntencaoVendaApiClient(http);
        fake.Disponivel = false;
        Check(!await client.CheckoutDisponivelAsync(default),
            "Web oculta checkout se API responde indisponivel");
        fake.Disponivel = true;
        Check(await client.CheckoutDisponivelAsync(default),
            "Web permite checkout somente com resposta positiva da API");
        Check(fake.Calls == 2 && fake.UltimaRota ==
            "/api/integracoes/asaas/checkout-publico/disponibilidade",
            "Preflight usa somente GET especifico e nao gera cobranca");
        fake.DevolverStatus = HttpStatusCode.ServiceUnavailable;
        try
        {
            await client.CheckoutDisponivelAsync(default);
            throw new Exception("FAIL: resposta 503 aceita como disponibilidade");
        }
        catch (HttpRequestException)
        {
            Console.WriteLine("PASS: indisponibilidade da API nunca vira permissao de escrita");
        }
    }

    private sealed class RespostaDisponibilidade : HttpMessageHandler
    {
        public bool Disponivel { get; set; }
        public int Calls { get; private set; }
        public string? UltimaRota { get; private set; }
        public HttpStatusCode DevolverStatus { get; set; } = HttpStatusCode.OK;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken ct)
        {
            Calls++;
            UltimaRota = request.RequestUri?.AbsolutePath;
            if (request.Method != HttpMethod.Get || request.Content is not null ||
                request.Headers.Contains("X-Checkout-Token"))
                throw new Exception("Preflight chamou API de forma insegura");
            return Task.FromResult(new HttpResponseMessage(DevolverStatus)
            {
                Content = new StringContent(Disponivel ? "{\"habilitado\":true,\"ambienteAsaas\":\"Sandbox\"}" :
                    "{\"habilitado\":false,\"ambienteAsaas\":\"Sandbox\"}", Encoding.UTF8, "application/json")
            });
        }
    }
}
