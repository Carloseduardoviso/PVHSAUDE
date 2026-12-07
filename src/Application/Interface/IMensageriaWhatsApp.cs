namespace PVHSAUDE.Application.Interface;

/// <summary>Eventos financeiros elegiveis, nunca derivados diretamente do payload do webhook.</summary>
public enum EventoNotificacaoFinanceira
{
    CobrancaCriada,
    VencimentoProximo,
    PagamentoConfirmado,
    PagamentoEstornado
}

/// <summary>Intencao de notificacao: nao equivale a autorizacao para enviar.</summary>
public sealed record IntencaoMensagemWhatsApp(
    Guid ReferenciaFinanceiraId,
    EventoNotificacaoFinanceira Evento,
    string Destinatario,
    bool ConsentimentoConfirmado,
    string TemplateAprovado);

/// <summary>Contrato futuro do provedor oficial; proibido envio automatico por padrao.</summary>
public interface IMensageriaWhatsApp
{
    Task EnviarAsync(IntencaoMensagemWhatsApp mensagem, CancellationToken ct);
}

/// <summary>Implementacao registrada ate existir outbox, consentimento e provedor homologado.</summary>
public sealed class MensageriaWhatsAppDesabilitada : IMensageriaWhatsApp
{
    public Task EnviarAsync(IntencaoMensagemWhatsApp mensagem, CancellationToken ct)
        => Task.FromException(new InvalidOperationException(
            "Mensageria WhatsApp desabilitada. Configure outbox, consentimento e provedor aprovado antes de qualquer envio."));
}
