using PVHSAUDE.Domain.Enuns;
namespace PVHSAUDE.Domain.Entities;

public class Usuario
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string NomeCompleto { get; set; } = "";
    public string Email { get; set; } = "";
    public string EmailNormalizado { get; set; } = "";
    public string SenhaHash { get; set; } = "";
    /// <summary>Rotação invalida todos os JWTs emitidos anteriormente.</summary>
    public Guid VersaoCredencial { get; set; } = Guid.NewGuid();
    public Role Role { get; set; }
    public bool Ativo { get; set; } = true;
    public DateTime? CriadoEmUtc { get; set; }
    public DateTime? UltimoLoginUtc { get; set; }
    public string MenusPermitidos { get; set; } = "";
    public string? CpfSolicitado { get; set; }
    public Guid? BeneficiarioId { get; set; }
    public Guid? CredenciadoId { get; private set; }

    public void VincularCredenciado(Guid credenciadoId)
    {
        if (Role != Role.Credenciado || BeneficiarioId != null || credenciadoId == Guid.Empty)
            throw new InvalidOperationException("Vínculo de credenciado inválido.");
        if (CredenciadoId == credenciadoId) return;
        CredenciadoId = credenciadoId;
        VersaoCredencial = Guid.NewGuid();
        MenusPermitidos = "";
    }
}
