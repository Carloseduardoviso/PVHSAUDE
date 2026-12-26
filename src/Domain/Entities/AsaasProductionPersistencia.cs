namespace PVHSAUDE.Domain.Entities;

// Modelo persistente separado, sem comportamento financeiro/ativacao.
// Nao reutiliza registros da inbox, fila ou baixa legadas do Sandbox.
public sealed class AsaasProductionEvento
{
    public string EventoId { get; private set; } = "";
    public string AmbienteAsaas { get; private set; } = "";
    public Guid DatabaseIdentity { get; private set; }
    public Guid ContaAsaasIdentidade { get; private set; }
    public string Tipo { get; private set; } = "";
    public string CobrancaId { get; private set; } = "";
    public string PayloadHash { get; private set; } = "";
    public DateTime RecebidoEmUtc { get; private set; }
    private AsaasProductionEvento() { }
}

public sealed class AsaasProductionFila
{
    public string EventoId { get; private set; } = "";
    public string AmbienteAsaas { get; private set; } = "";
    public Guid DatabaseIdentity { get; private set; }
    public Guid ContaAsaasIdentidade { get; private set; }
    public string Tipo { get; private set; } = "";
    public string CobrancaId { get; private set; } = "";
    public string PayloadHash { get; private set; } = "";
    public string Estado { get; private set; } = "";
    public int Tentativas { get; private set; }
    public Guid? LeaseId { get; private set; }
    public DateTime? LeaseAteUtc { get; private set; }
    public bool ExigeLedger { get; private set; }
    public Guid? LeaseConclusaoId { get; private set; }
    public Guid? LeaseDecisaoId { get; private set; }
    public DateTime EnfileiradoEmUtc { get; private set; }
    public DateTime AtualizadoEmUtc { get; private set; }
    private AsaasProductionFila() { }
}

public sealed class AsaasProductionDecisao
{
    public string EventoId { get; private set; } = "";
    public string AmbienteAsaas { get; private set; } = "";
    public Guid DatabaseIdentity { get; private set; }
    public Guid ContaAsaasIdentidade { get; private set; }
    public string Tipo { get; private set; } = "";
    public string CobrancaId { get; private set; } = "";
    public string PayloadHash { get; private set; } = "";
    public Guid LeaseId { get; private set; }
    public string StatusRemoto { get; private set; } = "";
    public string SnapshotHash { get; private set; } = "";
    public string ContextHash { get; private set; } = "";
    public int Tentativa { get; private set; }
    public DateTime RegistradoEmUtc { get; private set; }
    private AsaasProductionDecisao() { }
}

public sealed class AsaasProductionLedger
{
    public string EventoId { get; private set; } = "";
    public string AmbienteAsaas { get; private set; } = "";
    public Guid DatabaseIdentity { get; private set; }
    public Guid ContaAsaasIdentidade { get; private set; }
    public Guid LeaseId { get; private set; }
    public Guid LeaseAplicacaoId { get; private set; }
    public string CobrancaId { get; private set; } = "";
    public Guid ReservaId { get; private set; }
    public Guid SolicitacaoId { get; private set; }
    public Guid ClienteVinculoId { get; private set; }
    public string ClienteAsaasId { get; private set; } = "";
    public string OrigemTipo { get; private set; } = "";
    public Guid OrigemId { get; private set; }
    public Guid? TitularId { get; private set; }
    public string Operacao { get; private set; } = "";
    public decimal Valor { get; private set; }
    public string Meio { get; private set; } = "";
    public string PayloadHash { get; private set; } = "";
    public string SnapshotHash { get; private set; } = "";
    public DateTime RegistradoEmUtc { get; private set; }
    private AsaasProductionLedger() { }
}