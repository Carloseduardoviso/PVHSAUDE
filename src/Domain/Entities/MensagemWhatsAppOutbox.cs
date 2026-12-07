using System.Security.Cryptography;
using System.Text;

namespace PVHSAUDE.Domain.Entities;

/// <summary>Registro duravel da intencao de notificar. Nunca envia mensagens.</summary>
public sealed class MensagemWhatsAppOutbox
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid ReferenciaFinanceiraId { get; private set; }
    public string ChaveIdempotencia { get; private set; } = string.Empty;
    public string Evento { get; private set; } = string.Empty;
    public string Destinatario { get; private set; } = string.Empty;
    public string TemplateAprovado { get; private set; } = string.Empty;
    public bool ConsentimentoConfirmado { get; private set; }
    public string Estado { get; private set; } = "Pendente";
    public int Tentativas { get; private set; }
    public DateTime CriadoEmUtc { get; private set; } = DateTime.UtcNow;
    public DateTime? UltimaTentativaEmUtc { get; private set; }
    public DateTime? EnviadoEmUtc { get; private set; }

    private MensagemWhatsAppOutbox() { }

    public MensagemWhatsAppOutbox(Guid referenciaFinanceiraId, string evento, string destinatario,
        string templateAprovado, bool consentimentoConfirmado)
    {
        if (referenciaFinanceiraId == Guid.Empty) throw new ArgumentException("Referencia financeira invalida.");
        if (!consentimentoConfirmado) throw new InvalidOperationException("Sem consentimento WhatsApp.");
        if (evento is not ("CobrancaCriada" or "VencimentoProximo" or "PagamentoConfirmado" or "PagamentoEstornado"))
            throw new ArgumentException("Evento financeiro desconhecido.");
        if (string.IsNullOrWhiteSpace(destinatario) || destinatario.Length is < 11 or > 15 ||
            destinatario[0] == '0' || destinatario.Any(c => c < '0' || c > '9'))
            throw new ArgumentException("Destinatario WhatsApp invalido.");
        if (string.IsNullOrWhiteSpace(templateAprovado) || templateAprovado.Length > 100 ||
            templateAprovado.Any(c => !(char.IsAsciiLetterOrDigit(c) || c == '_')))
            throw new ArgumentException("Template WhatsApp invalido.");
        ReferenciaFinanceiraId = referenciaFinanceiraId;
        Evento = evento;
        Destinatario = destinatario;
        TemplateAprovado = templateAprovado;
        ConsentimentoConfirmado = true;
        ChaveIdempotencia = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            referenciaFinanceiraId.ToString("N") + ":" + evento + ":" + destinatario)));
    }
}
