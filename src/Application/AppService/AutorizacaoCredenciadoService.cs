using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;
using PVHSAUDE.Domain.Interfaces.Repository;

namespace PVHSAUDE.Application.AppService;

// Verificação interna da situação do estabelecimento.
// Não concede acesso a usuários sem vínculo autenticado.
public sealed class AutorizacaoCredenciadoService(IEntityRepository<Credenciado> credenciados)
{
    public async Task<bool> EstabelecimentoAtivoAsync(Guid credenciadoId, CancellationToken ct)
    {
        if (credenciadoId == Guid.Empty) return false;
        return await credenciados.ExisteAsync(
            x => x.Id == credenciadoId && x.StatusCredenciamento == StatusCredenciamento.Ativo, ct);
    }
}
