using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Interfaces.Repository;

namespace PVHSAUDE.Application.AppService;

// Servico interno; a autorizacao deve ser aplicada no endpoint.
public sealed class MensalidadeFinanceiraService(
    IEntityRepository<Contrato> contratos,
    IEntityRepository<Mensalidade> mensalidades,
    IUnitOfWork work)
{
    public async Task<Guid> GerarAsync(Guid contratoId, int numeroParcela, CancellationToken ct)
    {
        if (contratoId == Guid.Empty || numeroParcela < 1)
            throw new ServiceException(ServiceError.Validation, "Contrato ou parcela invalida.");
        await using var transaction = await work.BloquearContratoFinanceiroAsync(contratoId, ct);
        var contrato = await contratos.ObterAsync(x => x.Id == contratoId, ct)
            ?? throw new ServiceException(ServiceError.NotFound);
        if (contrato.DataCancelamento is not null)
            throw new ServiceException(ServiceError.Conflict, "Contrato cancelado.");
        Mensalidade mensalidade;
        try { mensalidade = new Mensalidade(contrato, numeroParcela); }
        catch (ArgumentException)
        {
            throw new ServiceException(ServiceError.Validation, "Vencimento da parcela invalido.");
        }
        catch (OverflowException)
        {
            throw new ServiceException(ServiceError.Validation, "Numero de parcela invalido.");
        }
        if (await mensalidades.ExisteAsync(x => x.ContratoId == contratoId &&
            (x.NumeroParcela == numeroParcela || x.Competencia == mensalidade.Competencia), ct))
            throw new ServiceException(ServiceError.Conflict, "Cobranca ja existente.");
        mensalidades.Adicionar(mensalidade);
        try { await work.SalvarAsync(ct); }
        catch (RegistroDuplicadoException)
        {
            throw new ServiceException(ServiceError.Conflict, "Cobranca ja existente.");
        }
        await transaction.CommitAsync(ct);
        return mensalidade.Id;
    }

    public async Task<int> GerarAteAsync(Guid contratoId, DateTime limite, CancellationToken ct)
    {
        if (contratoId == Guid.Empty || limite == default)
            throw new ServiceException(ServiceError.Validation, "Contrato ou limite invalido.");
        await using var transaction = await work.BloquearContratoFinanceiroAsync(contratoId, ct);
        var contrato = await contratos.ObterAsync(x => x.Id == contratoId, ct)
            ?? throw new ServiceException(ServiceError.NotFound);
        if (contrato.DataCancelamento is not null)
            throw new ServiceException(ServiceError.Conflict, "Contrato cancelado.");
        var existentes = await mensalidades.ListarAsync(x => x.ContratoId == contratoId, ct);
        var numeros = existentes.Select(x => x.NumeroParcela).ToHashSet();
        var competencias = existentes.Select(x => x.Competencia).ToHashSet();
        var novas = new List<Mensalidade>();
        var intervalo = contrato.Periodicidade switch
        {
            PVHSAUDE.Domain.Enuns.Periodicidade.Mensal => 1,
            PVHSAUDE.Domain.Enuns.Periodicidade.Trimestral => 3,
            PVHSAUDE.Domain.Enuns.Periodicidade.Semestral => 6,
            PVHSAUDE.Domain.Enuns.Periodicidade.Anual => 12,
            _ => throw new ServiceException(ServiceError.Validation, "Periodicidade invalida.")
        };
        var meses = (limite.Year - contrato.PrimeiroVencimento.Year) * 12 + limite.Month - contrato.PrimeiroVencimento.Month;
        if (meses >= 0)
        {
            var quantidade = meses / intervalo + 1;
            if (quantidade > 1200)
                throw new ServiceException(ServiceError.Validation, "Periodo de geracao excede o limite.");
            for (var parcela = 1; parcela <= quantidade; parcela++)
            {
                ct.ThrowIfCancellationRequested();
                var item = new Mensalidade(contrato, parcela);
                if (item.DataVencimento > limite.Date) break;
                if (numeros.Contains(parcela) || competencias.Contains(item.Competencia)) continue;
                novas.Add(item);
            }
        }
        foreach (var item in novas) mensalidades.Adicionar(item);
        if (novas.Count > 0)
        {
            try { await work.SalvarAsync(ct); }
            catch (RegistroDuplicadoException)
            {
                throw new ServiceException(ServiceError.Conflict, "Cobranca ja existente.");
            }
        }
        await transaction.CommitAsync(ct);
        return novas.Count;
    }
}
