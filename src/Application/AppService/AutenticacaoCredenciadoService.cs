using Microsoft.AspNetCore.Identity;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;
using PVHSAUDE.Domain.Interfaces.Repository;

namespace PVHSAUDE.Application.AppService;

// Autenticação interna. A emissão de sessão deve usar esquema exclusivo.
public sealed class AutenticacaoCredenciadoService(
    IEntityRepository<Usuario> usuarios,
    IEntityRepository<Credenciado> credenciados,
    IPasswordHasher<Usuario> hasher)
{
    private static readonly string DummyHash = new PasswordHasher<Usuario>().HashPassword(new Usuario(), Guid.NewGuid().ToString());

    public async Task<Usuario?> AutenticarAsync(string email, string senha, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(email) || email.Length > 254 || string.IsNullOrEmpty(senha) || senha.Length > 128)
            return null;
        var normalizado = email.Trim().ToUpperInvariant();
        var usuario = await usuarios.ObterAsync(x => x.EmailNormalizado == normalizado && x.Role == Role.Credenciado, ct);
        var resultado = hasher.VerifyHashedPassword(usuario ?? new Usuario(), usuario?.SenhaHash ?? DummyHash, senha);
        if (resultado == PasswordVerificationResult.Failed || usuario is null || !usuario.Ativo ||
            usuario.BeneficiarioId != null || usuario.CredenciadoId is not Guid id)
            return null;
        return await credenciados.ExisteAsync(x => x.Id == id && x.StatusCredenciamento == StatusCredenciamento.Ativo, ct)
            ? usuario : null;
    }
}
