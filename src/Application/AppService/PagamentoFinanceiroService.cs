using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Services;
using PVHSAUDE.Domain.Interfaces.Repository;

namespace PVHSAUDE.Application.AppService;

public sealed class PagamentoFinanceiroService(IEntityRepository<Mensalidade> mensalidades,
    IEntityRepository<Pagamento> pagamentos, IUnitOfWork work, IEntityRepository<AsaasBaixaFinanceira>? asaasBaixas = null)
{
    public async Task<Guid> RegistrarAsync(Guid contratoId, Guid mensalidadeId, Guid solicitacaoId,
        decimal valor, DateTime data, string forma, Guid usuarioId, string? observacao, CancellationToken ct)
    {
        if (contratoId == Guid.Empty || mensalidadeId == Guid.Empty || solicitacaoId == Guid.Empty || usuarioId == Guid.Empty)
            throw new ServiceException(ServiceError.Validation, "Identificadores obrigatorios.");
        await using var transaction = await work.BloquearContratoFinanceiroAsync(contratoId, ct);
        var mensalidade = await mensalidades.ObterAsync(x => x.Id == mensalidadeId && x.ContratoId == contratoId, ct)
            ?? throw new ServiceException(ServiceError.NotFound);
        var existente = await pagamentos.ObterAsync(x => x.Id == solicitacaoId, ct);
        if (existente is not null)
        {
            if (existente.MensalidadeId != mensalidadeId || existente.Valor != valor ||
                existente.DataPagamento != data.Date || existente.FormaPagamento != forma?.Trim() ||
                existente.RegistradoPorId != usuarioId || existente.Observacao != observacao?.Trim())
                throw new ServiceException(ServiceError.Conflict, "Solicitacao ja utilizada.");
            await transaction.CommitAsync(ct);
            return existente.Id;
        }
        var historico = await pagamentos.ListarAsync(x => x.MensalidadeId == mensalidadeId, ct);
        var externas = asaasBaixas is null ? [] : await asaasBaixas.ListarAsync(x => x.MensalidadeId == mensalidadeId, ct);
        var agora = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-4));
        Pagamento pagamento;
        try
        {
            RegraFinanceira.ValidarNovoPagamento(mensalidade, historico, valor, agora.Date, externas);
            pagamento = new Pagamento(mensalidade, valor, data, forma, usuarioId, agora, observacao, solicitacaoId);
        }
        catch (ArgumentException) { throw new ServiceException(ServiceError.Validation, "Dados de pagamento invalidos."); }
        catch (InvalidOperationException) { throw new ServiceException(ServiceError.Conflict, "Pagamento invalido para o saldo."); }
        pagamentos.Adicionar(pagamento);
        try { await work.SalvarAsync(ct); }
        catch (RegistroDuplicadoException) { throw new ServiceException(ServiceError.Conflict, "Solicitacao ja utilizada."); }
        await transaction.CommitAsync(ct);
        return pagamento.Id;
    }
    public async Task EstornarAsync(Guid contratoId, Guid mensalidadeId, Guid pagamentoId,
        Guid usuarioId, string motivo, CancellationToken ct)
    {
        if (contratoId == Guid.Empty || mensalidadeId == Guid.Empty || pagamentoId == Guid.Empty || usuarioId == Guid.Empty ||
            string.IsNullOrWhiteSpace(motivo) || motivo.Trim().Length > 500)
            throw new ServiceException(ServiceError.Validation, "Dados de estorno invalidos.");
        await using var transaction = await work.BloquearContratoFinanceiroAsync(contratoId, ct);
        var pagamento = await pagamentos.ObterAsync(x => x.Id == pagamentoId &&
            x.MensalidadeId == mensalidadeId && x.Mensalidade.ContratoId == contratoId, ct)
            ?? throw new ServiceException(ServiceError.NotFound);
        if (pagamento.EstornadoEmUtc is not null)
            throw new ServiceException(ServiceError.Conflict, "Pagamento ja estornado.");
        try { pagamento.Estornar(usuarioId, DateTimeOffset.UtcNow, motivo); }
        catch (ArgumentException) { throw new ServiceException(ServiceError.Validation, "Dados de estorno invalidos."); }
        catch (InvalidOperationException) { throw new ServiceException(ServiceError.Conflict, "Estorno indisponivel."); }
        await work.SalvarAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task CancelarCobrancaAsync(Guid contratoId, Guid mensalidadeId, Guid usuarioId, string motivo, CancellationToken ct)
    {
        if (contratoId == Guid.Empty || mensalidadeId == Guid.Empty || usuarioId == Guid.Empty ||
            string.IsNullOrWhiteSpace(motivo) || motivo.Trim().Length > 500)
            throw new ServiceException(ServiceError.Validation, "Dados de cancelamento invalidos.");
        await using var transaction = await work.BloquearContratoFinanceiroAsync(contratoId, ct);
        var mensalidade = await mensalidades.ObterAsync(x => x.Id == mensalidadeId && x.ContratoId == contratoId, ct, x => x.Contrato)
            ?? throw new ServiceException(ServiceError.NotFound);
        var historico = await pagamentos.ListarAsync(x => x.MensalidadeId == mensalidadeId, ct);
        var externas = asaasBaixas is null ? [] : await asaasBaixas.ListarAsync(x => x.MensalidadeId == mensalidadeId, ct);
        var agora = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-4));
        try
        {
            RegraFinanceira.ValidarCancelamento(mensalidade, historico, agora.Date, externas);
            mensalidade.Cancelar(usuarioId, agora, motivo);
        }
        catch (ArgumentException) { throw new ServiceException(ServiceError.Validation, "Dados de cancelamento invalidos."); }
        catch (InvalidOperationException) { throw new ServiceException(ServiceError.Conflict, "Cobranca ja cancelada ou com pagamentos ativos."); }
        await work.SalvarAsync(ct);
        await transaction.CommitAsync(ct);
    }
}
