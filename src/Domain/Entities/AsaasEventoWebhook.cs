namespace PVHSAUDE.Domain.Entities;

/// <summary>Deduplicacao de entregas do Asaas pelo identificador imutavel do evento.</summary>
public sealed class AsaasEventoWebhook
{
    public string EventoId { get; private set; } = "";
    public string Tipo { get; private set; } = "";
    public string CobrancaAsaasId { get; private set; } = "";
    public DateTime RecebidoEmUtc { get; private set; } = DateTime.UtcNow;
    public DateTime? ProcessadoEmUtc { get; private set; }

    private AsaasEventoWebhook() { }

    public AsaasEventoWebhook(string eventoId, string tipo, string cobrancaAsaasId)
    {
        if (string.IsNullOrWhiteSpace(eventoId) || eventoId.Length > 150 ||
            string.IsNullOrWhiteSpace(tipo) || tipo.Length > 100 ||
            string.IsNullOrWhiteSpace(cobrancaAsaasId) || cobrancaAsaasId.Length > 100)
            throw new ArgumentException("Evento Asaas invalido.");
        EventoId = eventoId.Trim();
        Tipo = tipo.Trim();
        CobrancaAsaasId = cobrancaAsaasId.Trim();
    }

    public void ConfirmarProcessamento()
    {
        if (ProcessadoEmUtc.HasValue) throw new InvalidOperationException("Evento ja processado.");
        ProcessadoEmUtc = DateTime.UtcNow;
    }
}
