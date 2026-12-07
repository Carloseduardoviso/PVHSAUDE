namespace PVHSAUDE.Domain.Entities;

/// <summary>
/// Guarda somente hash de token de recuperação de solicitação pública.
/// O token bruto nunca é persistido; um acesso se refere a um único pedido.
/// </summary>
public sealed class AcessoPublicoIntencao
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid IntencaoVendaId { get; private set; }
    public string TokenHash { get; private set; } = "";
    public DateTime CriadoEmUtc { get; private set; } = DateTime.UtcNow;
    public DateTime ExpiraEmUtc { get; private set; }
    private AcessoPublicoIntencao() { }

    public AcessoPublicoIntencao(Guid intencaoVendaId, string hash, DateTime expiraEmUtc)
    {
        if (intencaoVendaId == Guid.Empty || hash.Length != 64 ||
            !hash.All(Uri.IsHexDigit) || expiraEmUtc <= DateTime.UtcNow)
            throw new ArgumentException("Acesso publico invalido.");
        IntencaoVendaId = intencaoVendaId;
        TokenHash = hash;
        ExpiraEmUtc = expiraEmUtc;
    }
}
