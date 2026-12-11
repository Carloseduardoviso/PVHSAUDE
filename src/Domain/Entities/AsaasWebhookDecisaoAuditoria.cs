namespace PVHSAUDE.Domain.Entities;

/// <summary>Decisao humana imutavel sobre evento Sandbox; nao confirma pagamento.</summary>
public sealed class AsaasWebhookDecisaoAuditoria
{
    public Guid Id { get; private set; }
    public string EventoId { get; private set; } = "";
    public string AmbienteAsaas { get; private set; } = "Sandbox";
    public string Decisao { get; private set; } = "";
    public string ResponsavelId { get; private set; } = "";
    public string Justificativa { get; private set; } = "";
    public Guid LeaseId { get; private set; }
    public int Tentativa { get; private set; }
    public DateTime RegistradoEmUtc { get; private set; }

    private AsaasWebhookDecisaoAuditoria() { }

    public AsaasWebhookDecisaoAuditoria(string eventoId, Guid leaseId,
        int tentativa, string decisao, string responsavelId, string justificativa)
    {
        if (string.IsNullOrWhiteSpace(eventoId) || eventoId.Length > 150 ||
            leaseId == Guid.Empty || tentativa < 1 || tentativa > 3 ||
            decisao is not ("EncaminharRevisao" or "Rejeitar") ||
            string.IsNullOrWhiteSpace(responsavelId) || responsavelId.Length > 120 ||
            responsavelId.Any(char.IsControl) ||
            string.IsNullOrWhiteSpace(justificativa) || justificativa.Length < 12 ||
            justificativa.Length > 500 || justificativa.Any(char.IsControl))
            throw new ArgumentException("Decisao de auditoria invalida.");
        Id = Guid.NewGuid();
        EventoId = eventoId;
        LeaseId = leaseId;
        Tentativa = tentativa;
        Decisao = decisao;
        ResponsavelId = responsavelId.Trim();
        Justificativa = justificativa.Trim();
        RegistradoEmUtc = DateTime.UtcNow;
    }
}
