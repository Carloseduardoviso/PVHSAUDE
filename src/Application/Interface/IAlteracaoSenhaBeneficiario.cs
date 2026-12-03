namespace PVHSAUDE.Application.Interface;

public interface IAlteracaoSenhaBeneficiario
{
    Task AlterarAsync(Guid usuarioId, string senhaAtual, string novaSenha, CancellationToken ct);
}
