using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Interfaces.Repository;

namespace PVHSAUDE.Application.AppService;

// Servico interno: endpoints devem exigir AcessoFinanceiro antes da chamada.
public sealed class ContratoFinanceiroService(
    IEntityRepository<Contrato> contratos,
    IEntityRepository<Beneficiario> beneficiarios,
    IEntityRepository<Plano> planos,
    IUnitOfWork work)
{
    public async Task<Guid> CriarAsync(string numero, Guid beneficiarioId,
        DateTime contratacao, DateTime primeiroVencimento, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(numero) || numero.Trim().Length > 50)
            throw new ServiceException(ServiceError.Validation, "Numero de contrato invalido.");
        numero = numero.Trim();
        var beneficiario = await beneficiarios.ObterAsync(x => x.Id == beneficiarioId, ct)
            ?? throw new ServiceException(ServiceError.NotFound);
        var plano = await planos.ObterAsync(x => x.Id == beneficiario.PlanoId, ct)
            ?? throw new ServiceException(ServiceError.NotFound);
        if (await contratos.ExisteAsync(x => x.Numero == numero, ct))
            throw new ServiceException(ServiceError.Conflict, "Numero de contrato indisponivel.");
        Contrato contrato;
        try
        {
            contrato = new Contrato(numero, beneficiario.Id, plano.Id, plano.Valor,
                plano.Periodicidade, contratacao, primeiroVencimento);
        }
        catch (ArgumentException)
        {
            throw new ServiceException(ServiceError.Validation, "Dados contratuais invalidos.");
        }
        contratos.Adicionar(contrato);
        try { await work.SalvarAsync(ct); }
        catch (RegistroDuplicadoException)
        {
            throw new ServiceException(ServiceError.Conflict, "Numero de contrato indisponivel.");
        }
        return contrato.Id;
    }

    public async Task<Contrato> ObterAsync(Guid id, CancellationToken ct)
        => await contratos.ObterAsync(x => x.Id == id, ct)
            ?? throw new ServiceException(ServiceError.NotFound);

    public Task<List<Contrato>> ListarPorBeneficiarioAsync(Guid beneficiarioId, CancellationToken ct)
        => contratos.ListarAsync(x => x.BeneficiarioId == beneficiarioId, ct);
}
