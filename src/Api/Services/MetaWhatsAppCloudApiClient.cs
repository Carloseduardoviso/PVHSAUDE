using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Application.Interface;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Cliente de homologacao para a API oficial da Meta.
/// Restrito ao numero de teste e a um unico destinatario autorizado.
/// Nao registrado como IMensageriaWhatsApp nem chamado por worker ou controlador.
/// </summary>
public sealed class MetaWhatsAppCloudApiClient(HttpClient http, IConfiguration configuracao)
{
    private const string VersaoApi = "v27.0";
    private static readonly Uri GraphBase = new("https://graph.facebook.com/");

    public async Task<string> EnviarTemplateTesteAsync(IntencaoMensagemWhatsApp intencao, CancellationToken ct)
    {
        if (!configuracao.GetValue<bool>("WhatsApp:Meta:TesteHabilitado") ||
            !string.Equals(configuracao["WhatsApp:Meta:Ambiente"], "NumeroTeste", StringComparison.Ordinal))
            throw new InvalidOperationException("Envio pela Cloud API Meta desabilitado fora da homologacao autorizada.");

        if (!intencao.ConsentimentoConfirmado || intencao.ReferenciaFinanceiraId == Guid.Empty)
            throw new InvalidOperationException("Notificacao sem consentimento ou referencia financeira.");
        if (intencao.Evento is not (EventoNotificacaoFinanceira.CobrancaCriada or
            EventoNotificacaoFinanceira.VencimentoProximo or
            EventoNotificacaoFinanceira.PagamentoConfirmado or
            EventoNotificacaoFinanceira.PagamentoEstornado))
            throw new InvalidOperationException("Evento nao permitido para mensagem financeira.");

        var numeroTesteId = configuracao["WhatsApp:Meta:NumeroTesteId"];
        var destinatarioTeste = configuracao["WhatsApp:Meta:DestinatarioTeste"];
        var token = configuracao["WhatsApp:Meta:TokenAcesso"];
        var templateAutorizado = configuracao["WhatsApp:Meta:TemplateTesteAprovado"];
        if (string.IsNullOrWhiteSpace(numeroTesteId) || numeroTesteId.Length > 25 ||
            !numeroTesteId.All(char.IsAsciiDigit) ||
            string.IsNullOrWhiteSpace(destinatarioTeste) || destinatarioTeste.Length is < 11 or > 15 ||
            !destinatarioTeste.All(char.IsAsciiDigit) ||
            !string.Equals(destinatarioTeste, intencao.Destinatario, StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(token) || token.Length < 16 || token.Any(char.IsWhiteSpace) ||
            string.IsNullOrWhiteSpace(templateAutorizado) || templateAutorizado.Length > 100 ||
            !templateAutorizado.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') ||
            !string.Equals(templateAutorizado, intencao.TemplateAprovado, StringComparison.Ordinal))
            throw new InvalidOperationException("Numero de teste, destino autorizado, token ou template nao configurado.");

        var payload = new
        {
            messaging_product = "whatsapp",
            recipient_type = "individual",
            to = intencao.Destinatario,
            type = "template",
            template = new { name = intencao.TemplateAprovado, language = new { code = "pt_BR" } }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post,
            new Uri(GraphBase, VersaoApi + "/" + numeroTesteId + "/messages"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Content = JsonContent.Create(payload);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        // Nao registrar nem retransmitir corpo de erro remoto, destinatario ou token.
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException("Cloud API Meta rejeitou a requisicao de teste (HTTP " + (int)response.StatusCode + ").");
        using var resposta = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        if (!resposta.RootElement.TryGetProperty("messages", out var mensagens) ||
            mensagens.ValueKind != JsonValueKind.Array || mensagens.GetArrayLength() != 1 ||
            !mensagens[0].TryGetProperty("id", out var identificador) ||
            identificador.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(identificador.GetString()))
            throw new InvalidOperationException("Cloud API Meta retornou resposta de envio invalida.");
        // O identificador da plataforma serve para correlacao de status posterior.
        return identificador.GetString()!;
    }
}
