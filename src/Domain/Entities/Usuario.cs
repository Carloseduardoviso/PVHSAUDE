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
    public string MenusPermitidos { get; set; } = "";
    public string? CpfSolicitado { get; set; }
    public Guid? BeneficiarioId { get; set; }
}
