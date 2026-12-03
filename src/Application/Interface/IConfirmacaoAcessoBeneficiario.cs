namespace PVHSAUDE.Application.Interface;

public interface IConfirmacaoAcessoBeneficiario
{
    Task SolicitarAsync(string cpf, CancellationToken ct);
    Task ConfirmarAsync(string cpf, string codigo, string novaSenha, CancellationToken ct);
}
