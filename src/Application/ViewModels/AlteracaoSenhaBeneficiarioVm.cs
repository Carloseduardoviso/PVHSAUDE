using System.ComponentModel.DataAnnotations;

namespace PVHSAUDE.Application.ViewModels;

public sealed class AlteracaoSenhaBeneficiarioVm
{
    [Required, StringLength(128)]
    public string SenhaAtual { get; set; } = "";
    [Required, StringLength(128, MinimumLength = 8)]
    public string NovaSenha { get; set; } = "";
}
