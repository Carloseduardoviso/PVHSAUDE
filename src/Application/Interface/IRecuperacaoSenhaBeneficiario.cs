namespace PVHSAUDE.Application.Interface;

public interface IRecuperacaoSenhaBeneficiario
{
    Task SolicitarAsync(string cpf, CancellationToken ct);
    Task RedefinirAsync(string cpf, string codigo, string novaSenha, CancellationToken ct);
}
