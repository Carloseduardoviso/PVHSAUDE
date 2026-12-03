namespace PVHSAUDE.Domain.Entities;

public class Pagamento
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid MensalidadeId { get; private set; }
    public Mensalidade Mensalidade { get; private set; } = null!;
    public decimal Valor { get; private set; }
    public DateTime DataPagamento { get; private set; }
    public string FormaPagamento { get; private set; } = string.Empty;
    public string? Observacao { get; private set; }
    public Guid RegistradoPorId { get; private set; }
    public DateTime RegistradoEmUtc { get; private set; }
    public DateTime? EstornadoEmUtc { get; private set; }
    public Guid? EstornadoPorId { get; private set; }
    public string? MotivoEstorno { get; private set; }

    private Pagamento() { }

    public Pagamento(Mensalidade mensalidade, decimal valor, DateTime dataPagamento,
        string formaPagamento, Guid registradoPorId, DateTimeOffset registradoEm,
        string? observacao = null, Guid? solicitacaoId = null)
    {
        ArgumentNullException.ThrowIfNull(mensalidade);
        if (mensalidade.DataCancelamento is not null)
            throw new InvalidOperationException("Cobranca cancelada.");
        if (valor <= 0 || valor > mensalidade.Valor || decimal.Round(valor, 2) != valor)
            throw new ArgumentOutOfRangeException(nameof(valor));
        if (dataPagamento == default || dataPagamento.Date > registradoEm.Date)
            throw new ArgumentOutOfRangeException(nameof(dataPagamento));
        if (registradoPorId == Guid.Empty) throw new ArgumentException("Responsavel obrigatorio.", nameof(registradoPorId));
        if (string.IsNullOrWhiteSpace(formaPagamento) || formaPagamento.Trim().Length > 50)
            throw new ArgumentException("Forma de pagamento invalida.", nameof(formaPagamento));
        if (observacao?.Trim().Length > 500) throw new ArgumentOutOfRangeException(nameof(observacao));
        if (solicitacaoId == Guid.Empty) throw new ArgumentException("Solicitacao invalida.", nameof(solicitacaoId));
        Id = solicitacaoId ?? Id;
        Mensalidade = mensalidade;
        MensalidadeId = mensalidade.Id;
        Valor = valor;
        DataPagamento = dataPagamento.Date;
        FormaPagamento = formaPagamento.Trim();
        Observacao = observacao?.Trim();
        RegistradoPorId = registradoPorId;
        RegistradoEmUtc = registradoEm.UtcDateTime;
    }

    public void Estornar(Guid responsavelId, DateTimeOffset instante, string motivo)
    {
        if (EstornadoEmUtc is not null) throw new InvalidOperationException("Pagamento ja estornado.");
        if (responsavelId == Guid.Empty) throw new ArgumentException("Responsavel obrigatorio.", nameof(responsavelId));
        if (instante.UtcDateTime < RegistradoEmUtc) throw new ArgumentOutOfRangeException(nameof(instante));
        if (string.IsNullOrWhiteSpace(motivo) || motivo.Trim().Length > 500)
            throw new ArgumentException("Motivo de estorno invalido.", nameof(motivo));
        EstornadoPorId = responsavelId;
        EstornadoEmUtc = instante.UtcDateTime;
        MotivoEstorno = motivo.Trim();
    }
}
