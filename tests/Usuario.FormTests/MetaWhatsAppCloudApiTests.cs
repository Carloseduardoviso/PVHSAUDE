using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Application.Interface;

internal static class MetaWhatsAppCloudApiTests
{
    public static async Task Run()
    {
        var envio = new IntencaoMensagemWhatsApp(Guid.NewGuid(), EventoNotificacaoFinanceira.PagamentoConfirmado,
            "5569999999999", true, "pagamento_confirmado");
        var transporte = new TransporteFalso();
        using var http = new HttpClient(transporte);
        var desabilitado = new MetaWhatsAppCloudApiClient(http, new ConfigurationBuilder().Build());
        await Bloqueado(() => desabilitado.EnviarTemplateTesteAsync(envio, CancellationToken.None));
        Verificar(transporte.Requisicoes == 0, "configuracao ausente impede qualquer HTTP");

        var configuracao = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["WhatsApp:Meta:TesteHabilitado"] = "true",
            ["WhatsApp:Meta:Ambiente"] = "NumeroTeste",
            ["WhatsApp:Meta:NumeroTesteId"] = "1234567890",
            ["WhatsApp:Meta:DestinatarioTeste"] = "5569999999999",
            ["WhatsApp:Meta:TokenAcesso"] = "token-ficticio-testes-123456789",
            ["WhatsApp:Meta:TemplateTesteAprovado"] = "pagamento_confirmado"
        }).Build();
        var cliente = new MetaWhatsAppCloudApiClient(http, configuracao);
        await Bloqueado(() => cliente.EnviarTemplateTesteAsync(envio with { ConsentimentoConfirmado = false }, CancellationToken.None));
        await Bloqueado(() => cliente.EnviarTemplateTesteAsync(envio with { Destinatario = "5569888888888" }, CancellationToken.None));
        await Bloqueado(() => cliente.EnviarTemplateTesteAsync(envio with { TemplateAprovado = "outro_template" }, CancellationToken.None));
        Verificar(transporte.Requisicoes == 0, "sem consentimento, outro numero e outro template bloqueados antes de HTTP");

        var mensagemId = await cliente.EnviarTemplateTesteAsync(envio, CancellationToken.None);
        Verificar(mensagemId == "wamid.simulado" && transporte.Requisicoes == 1,
            "homologacao com resposta HTTP simulada retornou id da mensagem");
        Verificar(transporte.Metodo == HttpMethod.Post && transporte.Url ==
            "https://graph.facebook.com/v27.0/1234567890/messages", "endpoint Meta oficial fixo, HTTPS e POST");
        Verificar(transporte.Autorizacao == "Bearer token-ficticio-testes-123456789",
            "token somente no cabecalho Authorization Bearer");
        using var corpo = JsonDocument.Parse(transporte.Corpo!);
        var json = corpo.RootElement;
        Verificar(json.GetProperty("messaging_product").GetString() == "whatsapp" &&
            json.GetProperty("type").GetString() == "template" &&
            json.GetProperty("to").GetString() == envio.Destinatario &&
            json.GetProperty("template").GetProperty("name").GetString() == envio.TemplateAprovado &&
            json.GetProperty("template").GetProperty("language").GetProperty("code").GetString() == "pt_BR" &&
            !transporte.Corpo!.Contains("token-ficticio"), "payload template pt_BR sem token no corpo");
    }

    private static async Task Bloqueado(Func<Task<string>> executar)
    {
        try { await executar(); throw new Exception("Envio indevido permitido."); }
        catch (InvalidOperationException) { }
    }

    private static void Verificar(bool aprovado, string descricao)
    {
        if (!aprovado) throw new Exception("Meta Cloud API: " + descricao);
        Console.WriteLine("PASS: Meta Cloud API - " + descricao);
    }

    private sealed class TransporteFalso : HttpMessageHandler
    {
        public int Requisicoes;
        public string? Url;
        public HttpMethod? Metodo;
        public string? Autorizacao;
        public string? Corpo;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requisicoes++;
            Url = request.RequestUri?.ToString();
            Metodo = request.Method;
            Autorizacao = request.Headers.Authorization?.ToString();
            Corpo = await request.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new StringContent("{\"messages\":[{\"id\":\"wamid.simulado\"}]}") };
        }
    }
}
