using System.Net;
using System.Net.Sockets;
using Web.Services;

internal static class ApiConnectionRetryTests
{
    public static async Task Run()
    {
        var transport = new UnavailableThenAvailableHandler(2);
        using var client = new HttpClient(new ApiConnectionRetryHandler(TimeSpan.Zero, 3)
        {
            InnerHandler = transport
        });

        using var response = await client.GetAsync("https://api.test/health");
        if (response.StatusCode != HttpStatusCode.OK || transport.Attempts != 3)
            throw new Exception("A Web deve aguardar a API ficar disponível antes de falhar.");

        Console.WriteLine("PASS: conexão da API é repetida durante a inicialização.");

        var transportCancel = new UnavailableThenAvailableHandler(5);
        using var cancelClient = new HttpClient(new ApiConnectionRetryHandler(TimeSpan.FromSeconds(2), 20)
        {
            InnerHandler = transportCancel
        });
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        try
        {
            await cancelClient.GetAsync("https://api.test/health", canceled.Token);
            throw new Exception("FAIL: cancelamento ignorado.");
        }
        catch (OperationCanceledException) when (canceled.IsCancellationRequested)
        {
            Console.WriteLine("PASS: cancelamento do usuario interrompe a tentativa imediatamente.");
        }
        if (transportCancel.Attempts > 1)
            throw new Exception("FAIL: tentativa repetida apos cancelamento.");
    }

    private sealed class UnavailableThenAvailableHandler(int failures) : HttpMessageHandler
    {
        public int Attempts { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Attempts++;
            if (Attempts <= failures)
                throw new HttpRequestException("API ainda iniciando.", new SocketException((int)SocketError.ConnectionRefused));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}
