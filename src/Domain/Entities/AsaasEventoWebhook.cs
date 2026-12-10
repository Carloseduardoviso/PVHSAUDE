namespace PVHSAUDE.Domain.Entities;

/// <summary>Deduplicacao de entregas do Asaas pelo identificador imutavel do evento.</summary>
public sealed class AsaasEventoWebhook
{
    // Registro legado pertence apenas ao Sandbox; nao converter automaticamente em producao.
    public string AmbienteAsaas { get; private set; } = "Sandbox";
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

    public void ExigirAmbiente(string ambiente)
    {
        if (!string.Equals(AmbienteAsaas, ambiente, StringComparison.Ordinal))
            throw new InvalidOperationException("Evento Asaas pertence a outro ambiente.");
    }

    public void ConfirmarProcessamento()
    {
        if (ProcessadoEmUtc.HasValue) throw new InvalidOperationException("Evento ja processado.");
        ProcessadoEmUtc = DateTime.UtcNow;
    }
}
