using PVHSAUDE.Application.Interface;
using PVHSAUDE.Application.ViewModels;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Interfaces.Repository;

namespace PVHSAUDE.Application.AppService;

public sealed class MenuCredenciamentoService(IEntityRepository<MenuCredenciamento> repository, IUnitOfWork work) : IMenuCredenciamentoService
{
    public async Task<List<MenuCredenciamentoRespostaVm>> ListarAsync(bool somenteAtivos, CancellationToken ct)
    {
        var itens = await repository.ListarAsync(somenteAtivos ? x => x.Ativo : null, ct);
        var mapa = itens.ToDictionary(x => x.Id, x => new MenuCredenciamentoRespostaVm(x.Id, x.Nome, x.MenuPaiId, x.Ativo, x.Ordem, []));
        return itens.Where(x => x.MenuPaiId is null).OrderBy(x => x.Ordem).ThenBy(x => x.Nome)
            .Select(x => Montar(x, mapa, itens)).ToList();
    }

    public async Task<MenuCredenciamentoRespostaVm> CriarAsync(MenuCredenciamentoVm vm, CancellationToken ct)
    {
        var nome = Nome(vm.Nome);
        await Validar(vm.MenuPaiId, nome, null, ct);
        var entity = new MenuCredenciamento(nome, vm.MenuPaiId, vm.Ordem);
        repository.Adicionar(entity);
        await work.SalvarAsync(ct);
        return new(entity.Id, entity.Nome, entity.MenuPaiId, entity.Ativo, entity.Ordem, []);
    }

    public async Task<MenuCredenciamentoRespostaVm> AtualizarAsync(Guid id, MenuCredenciamentoVm vm, CancellationToken ct)
    {
        var entity = await repository.ObterAsync(x => x.Id == id, ct) ?? throw new ServiceException(ServiceError.NotFound);
        if (vm.MenuPaiId == id) throw new ServiceException(ServiceError.Invalid, "Um menu não pode ser pai de si mesmo.");
        var nome = Nome(vm.Nome);
        await Validar(vm.MenuPaiId, nome, id, ct);
        entity.Atualizar(nome, vm.MenuPaiId, vm.Ordem);
        entity.DefinirAtivo(vm.Ativo);
        await work.SalvarAsync(ct);
        return new(entity.Id, entity.Nome, entity.MenuPaiId, entity.Ativo, entity.Ordem, []);
    }

    private async Task Validar(Guid? pai, string nome, Guid? id, CancellationToken ct)
    {
        if (pai is Guid paiId && !await repository.ExisteAsync(x => x.Id == paiId, ct))
            throw new ServiceException(ServiceError.Invalid, "Menu pai não encontrado.");
        var visitados = new HashSet<Guid>();
        var ancestral = pai;
        while (ancestral is Guid atual)
        {
            if (atual == id || !visitados.Add(atual))
                throw new ServiceException(ServiceError.Invalid, "Nao e permitido criar um ciclo na hierarquia de menus.");
            var item = await repository.ObterAsync(x => x.Id == atual, ct);
            ancestral = item?.MenuPaiId;
        }
        if (await repository.ExisteAsync(x => x.Id != id && x.MenuPaiId == pai && x.Nome.ToUpper() == nome.ToUpper(), ct))
            throw new ServiceException(ServiceError.Conflict, "Já existe um menu com este nome neste nível.");
    }

    private static string Nome(string nome) => string.IsNullOrWhiteSpace(nome) ? throw new ServiceException(ServiceError.Invalid, "Informe o nome do menu.") : nome.Trim();

    private static MenuCredenciamentoRespostaVm Montar(MenuCredenciamento item, Dictionary<Guid, MenuCredenciamentoRespostaVm> mapa, IReadOnlyCollection<MenuCredenciamento> todos) =>
        mapa[item.Id] with { Submenus = todos.Where(x => x.MenuPaiId == item.Id).OrderBy(x => x.Ordem).ThenBy(x => x.Nome).Select(x => Montar(x, mapa, todos)).ToList() };
}
