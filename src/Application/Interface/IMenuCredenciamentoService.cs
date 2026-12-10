using PVHSAUDE.Application.ViewModels;

namespace PVHSAUDE.Application.Interface;

public interface IMenuCredenciamentoService
{
    Task<List<MenuCredenciamentoRespostaVm>> ListarAsync(bool somenteAtivos, CancellationToken ct);
    Task<MenuCredenciamentoRespostaVm> CriarAsync(MenuCredenciamentoVm vm, CancellationToken ct);
    Task<MenuCredenciamentoRespostaVm> AtualizarAsync(Guid id, MenuCredenciamentoVm vm, CancellationToken ct);
}
