using Microsoft.AspNetCore.Identity;
using PVHSAUDE.Application.AppService;
using PVHSAUDE.Application.Interface;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;
using PVHSAUDE.Domain.Interfaces.Repository;

namespace PVHSAUDE.Api.Services;

public sealed class AlteracaoSenhaBeneficiarioService(
    IEntityRepository<Usuario> usuarios,
    IEntityRepository<RecuperacaoSenhaBeneficiario> recuperacoes,
    IUnitOfWork work,
    IPasswordHasher<Usuario> hasher,
    TimeProvider clock,
    ILogger<AlteracaoSenhaBeneficiarioService> logger,
    IEntityRepository<VerificacaoAcessoBeneficiario> verificacoes) : IAlteracaoSenhaBeneficiario
{
    public async Task AlterarAsync(Guid usuarioId, string senhaAtual, string novaSenha, CancellationToken ct)
    {
        if (usuarioId == Guid.Empty)
            throw new ServiceException(ServiceError.Unauthorized, "Sessão inválida.");
        if (string.IsNullOrWhiteSpace(senhaAtual) || senhaAtual.Length > 128 ||
            string.IsNullOrWhiteSpace(novaSenha) || novaSenha.Length is < 8 or > 128)
            throw new ServiceException(ServiceError.Validation, "Informe uma senha atual e uma nova senha válida.");

        var resumo = (await usuarios.ListarAsync(x => x.Id == usuarioId, ct)).SingleOrDefault();
        if (resumo is null || !resumo.Ativo || resumo.Role != Role.Beneficiario ||
            resumo.BeneficiarioId is null || string.IsNullOrWhiteSpace(resumo.CpfSolicitado))
            throw new ServiceException(ServiceError.Unauthorized, "Conta indisponível.");

        // Serializa todas as alterações de credenciais por CPF com a recuperação de senha.
        await using var bloqueio = await work.BloquearConfirmacaoAsync(resumo.CpfSolicitado, ct);
        var conta = await usuarios.ObterAsync(x => x.Id == usuarioId, ct);
        if (conta is null || !conta.Ativo || conta.Role != Role.Beneficiario ||
            conta.BeneficiarioId is null || conta.CpfSolicitado != resumo.CpfSolicitado)
            throw new ServiceException(ServiceError.Unauthorized, "Conta indisponível.");

        if (hasher.VerifyHashedPassword(conta, conta.SenhaHash, senhaAtual) == PasswordVerificationResult.Failed)
        {
            logger.LogWarning("Tentativa de alteração de senha com credencial incorreta para usuário {UsuarioId}.", usuarioId);
            throw new ServiceException(ServiceError.Validation, "Senha atual incorreta.");
        }
        if (hasher.VerifyHashedPassword(conta, conta.SenhaHash, novaSenha) != PasswordVerificationResult.Failed)
            throw new ServiceException(ServiceError.Validation, "A nova senha precisa ser diferente da senha atual.");

        conta.SenhaHash = hasher.HashPassword(conta, novaSenha);
        conta.VersaoCredencial = Guid.NewGuid();

        var agora = clock.GetUtcNow().UtcDateTime;
        var codigos = await recuperacoes.ListarAsync(x => x.UsuarioId == usuarioId && x.ConsumidoEmUtc == null, ct);
        foreach (var codigoResumo in codigos)
        {
            var codigo = await recuperacoes.ObterAsync(x => x.Id == codigoResumo.Id, ct);
            codigo?.Consumir(agora);
        }
        var confirmacoes = await verificacoes.ListarAsync(x => x.UsuarioId == usuarioId && x.ConsumidoEmUtc == null, ct);
        foreach (var resumoConfirmacao in confirmacoes)
        {
            var confirmacao = await verificacoes.ObterAsync(x => x.Id == resumoConfirmacao.Id, ct);
            confirmacao?.Consumir(agora);
        }

        await work.SalvarAsync(ct);
        await bloqueio.CommitAsync(ct);
        logger.LogInformation("Senha alterada; sessões e códigos de recuperação e confirmação revogados para usuário {UsuarioId}.", usuarioId);
    }
}
