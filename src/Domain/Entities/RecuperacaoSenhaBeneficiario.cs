namespace PVHSAUDE.Domain.Entities;

/// <summary>Código de uso único com finalidade exclusiva de redefinição da senha.</summary>
public sealed class RecuperacaoSenhaBeneficiario
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid UsuarioId { get; private set; }
    public Guid BeneficiarioId { get; private set; }
    public string Destinatario { get; private set; } = "";
    public string CodigoHash { get; private set; } = "";
    public DateTime CriadoEmUtc { get; private set; }
    public DateTime ExpiraEmUtc { get; private set; }
    public int Tentativas { get; private set; }
    public DateTime? ConsumidoEmUtc { get; private set; }

    private RecuperacaoSenhaBeneficiario() { }

    public RecuperacaoSenhaBeneficiario(Guid usuarioId, Guid beneficiarioId, string destinatario,
        string codigoHash, DateTime agoraUtc, TimeSpan validade)
    {
        UsuarioId = usuarioId;
        BeneficiarioId = beneficiarioId;
        Destinatario = destinatario;
        CodigoHash = codigoHash;
        CriadoEmUtc = agoraUtc;
        ExpiraEmUtc = agoraUtc.Add(validade);
    }

    public bool PodeValidar(DateTime agoraUtc) =>
        ConsumidoEmUtc is null && ExpiraEmUtc > agoraUtc && Tentativas < 5;

    public void RegistrarTentativa() => Tentativas++;
    public void Consumir(DateTime agoraUtc) => ConsumidoEmUtc = agoraUtc;
}
