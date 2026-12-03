using System.ComponentModel.DataAnnotations;

namespace PVHSAUDE.Web.Areas.Beneficiario.Models;

public class ConfirmacaoBeneficiarioContaVm
{
    [Required(ErrorMessage = "Informe seu CPF."), RegularExpression(@"(?:\d{11}|\d{3}\.\d{3}\.\d{3}-\d{2})", ErrorMessage = "Informe um CPF completo."), Display(Name = "CPF")]
    public string Cpf { get; set; } = "";

    [Required(ErrorMessage = "Informe o código enviado ao e-mail."), RegularExpression(@"\d{6}", ErrorMessage = "O código precisa de seis dígitos."), Display(Name = "Código de confirmação")]
    public string Codigo { get; set; } = "";

    [Required(ErrorMessage = "Defina sua senha após confirmar o código."), StringLength(128, MinimumLength = 8), DataType(DataType.Password), Display(Name = "Nova senha")]
    public string NovaSenha { get; set; } = "";

    [Required, Compare(nameof(NovaSenha), ErrorMessage = "As senhas não conferem."), DataType(DataType.Password), Display(Name = "Confirmar nova senha")]
    public string ConfirmarNovaSenha { get; set; } = "";
}
