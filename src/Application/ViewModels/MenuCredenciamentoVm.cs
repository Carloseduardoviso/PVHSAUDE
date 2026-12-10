using System.ComponentModel.DataAnnotations;

namespace PVHSAUDE.Application.ViewModels;

public class MenuCredenciamentoVm
{
    public Guid Id { get; set; }
    [Required, StringLength(120)]
    public string Nome { get; set; } = string.Empty;
    public Guid? MenuPaiId { get; set; }
    public bool Ativo { get; set; } = true;
    public int Ordem { get; set; }
}

public record MenuCredenciamentoRespostaVm(Guid Id, string Nome, Guid? MenuPaiId, bool Ativo, int Ordem, List<MenuCredenciamentoRespostaVm>? Submenus = null);
