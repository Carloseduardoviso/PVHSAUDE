using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;
using PVHSAUDE.Domain.Interfaces.Repository;

namespace PVHSAUDE.Application.AppService;

// Regra interna; não expõe endpoint nem dados pessoais.
public sealed class ElegibilidadeCarteirinhaService(IEntityRepository<Beneficiario> beneficiarios, ConsultaInadimplenciaService inadimplencia)
{
    public async Task<bool> ConsultarAsync(Guid id, string codigo, DateTime hoje, CancellationToken ct)
    {
        if (id == Guid.Empty || string.IsNullOrWhiteSpace(codigo)) return false;
        var registros = await beneficiarios.ListarAsync(
            x => x.Id == id || x.Dependentes.Any(d => d.Id == id), ct, x => x.Dependentes);
        if (registros.Count != 1) return false;
        var titular = registros[0];
        var corresponde = titular.Id == id
            ? string.Equals(titular.Codigo, codigo, StringComparison.Ordinal)
            : titular.Dependentes.Count(d => d.Id == id && string.Equals(d.Codigo, codigo, StringComparison.Ordinal)) == 1;
        if (!corresponde || RegraSituacaoCarteirinha.Avaliar(titular.Status, titular.DataInicio, titular.DataValidade, hoje)
            != SituacaoCarteirinha.Ativa) return false;
        return !await inadimplencia.PossuiPendenciaAsync(titular.Id, hoje, ct);
    }
}
