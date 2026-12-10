using Microsoft.AspNetCore.Identity;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;
using PVHSAUDE.Domain.Interfaces.Repository;

namespace PVHSAUDE.Application.AppService;

// Serviço interno, a ser chamado exclusivamente por gestão administrativa autorizada.
public sealed class GestaoAcessoCredenciadoService(
    IEntityRepository<Usuario> usuarios,
    IEntityRepository<Credenciado> credenciados,
    IUnitOfWork work,
    IPasswordHasher<Usuario> hasher)
{
    public async Task<List<AcessoCredenciadoVm>> ListarAsync(Guid credenciadoId, CancellationToken ct) =>
        (await usuarios.ListarAsync(x => x.CredenciadoId == credenciadoId && x.Role == Role.Credenciado, ct))
        .OrderBy(x => x.NomeCompleto)
        .Select(x => new AcessoCredenciadoVm(x.Id, x.NomeCompleto, x.Email, x.Ativo, x.CriadoEmUtc, x.UltimoLoginUtc))
        .ToList();
    public async Task<Guid> CriarAsync(Guid credenciadoId, string nome, string email, string senha, CancellationToken ct)
    {
        nome = nome.Trim();
        email = email.Trim();
        if (nome.Length is < 1 or > 200 || email.Length > 254 ||
            !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(email) ||
            senha.Length is < 12 or > 128)
            throw new ServiceException(ServiceError.Validation, "Dados de acesso inválidos.");
        await using var transaction = await work.BloquearUsuariosAsync(ct);
        if (!await credenciados.ExisteAsync(x => x.Id == credenciadoId && x.StatusCredenciamento == StatusCredenciamento.Ativo, ct))
            throw new ServiceException(ServiceError.Validation, "Estabelecimento não está ativo.");
        var normalizado = email.ToUpperInvariant();
        if (await usuarios.ExisteAsync(x => x.EmailNormalizado == normalizado, ct))
            throw new ServiceException(ServiceError.Conflict, "E-mail indisponível.");
        var usuario = new Usuario { NomeCompleto = nome, Email = email, EmailNormalizado = normalizado,
            Role = Role.Credenciado, Ativo = false };
        usuario.VincularCredenciado(credenciadoId);
        usuario.SenhaHash = hasher.HashPassword(usuario, senha);
        usuarios.Adicionar(usuario);
        await work.SalvarAsync(ct);
        await transaction.CommitAsync(ct);
        return usuario.Id;
    }

    public async Task<Guid?> DefinirAtivoAsync(Guid usuarioId, bool ativo, CancellationToken ct)
    {
        await using var transaction = await work.BloquearUsuariosAsync(ct);
        var usuario = await usuarios.ObterAsync(x => x.Id == usuarioId && x.Role == Role.Credenciado, ct)
            ?? throw new ServiceException(ServiceError.NotFound);
        if (ativo && (usuario.CredenciadoId is not Guid id || usuario.BeneficiarioId != null ||
            !await credenciados.ExisteAsync(x => x.Id == id && x.StatusCredenciamento == StatusCredenciamento.Ativo, ct)))
            throw new ServiceException(ServiceError.Validation, "Estabelecimento não está ativo ou vínculo inválido.");
        if (usuario.Ativo != ativo)
        {
            usuario.Ativo = ativo;
            usuario.VersaoCredencial = Guid.NewGuid();
            await work.SalvarAsync(ct);
        }
        await transaction.CommitAsync(ct);
        return usuario.CredenciadoId;
    }
}

public sealed record AcessoCredenciadoVm(Guid UsuarioId, string Nome, string Email, bool Ativo, DateTime? CriadoEmUtc, DateTime? UltimoLoginUtc);
