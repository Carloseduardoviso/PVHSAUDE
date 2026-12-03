using System.ComponentModel.DataAnnotations;

namespace PVHSAUDE.Application.ViewModels;

public class ConfirmacaoAcessoBeneficiarioVm
{
    [Required, RegularExpression(@"(?:\d{11}|\d{3}\.\d{3}\.\d{3}-\d{2})")]
    public string Cpf { get; set; } = "";

    [Required, RegularExpression(@"\d{6}", ErrorMessage = "Informe os seis dígitos do código.")]
    public string Codigo { get; set; } = "";

    [Required, StringLength(128, MinimumLength = 8)]
    public string NovaSenha { get; set; } = "";
}
