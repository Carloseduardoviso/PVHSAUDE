using PVHSAUDE.Domain.Enuns;

namespace PVHSAUDE.Domain.Entities;

public class Mensalidade
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid ContratoId { get; private set; }
    public Contrato Contrato { get; private set; } = null!;
    public int NumeroParcela { get; private set; }
    public DateTime Competencia { get; private set; }
    public DateTime DataVencimento { get; private set; }
    public decimal Valor { get; private set; }
    public DateTime? DataCancelamento { get; private set; }
    public string? MotivoCancelamento { get; private set; }
    public Guid? CanceladoPorId { get; private set; }
    public DateTime? CanceladoEmUtc { get; private set; }

    private Mensalidade() { }

    public Mensalidade(Contrato contrato, int numeroParcela)
    {
        ArgumentNullException.ThrowIfNull(contrato);
        if (numeroParcela < 1) throw new ArgumentOutOfRangeException(nameof(numeroParcela));
        var meses = contrato.Periodicidade switch
        {
            Periodicidade.Mensal => 1,
            Periodicidade.Trimestral => 3,
            Periodicidade.Semestral => 6,
            Periodicidade.Anual => 12,
            _ => throw new ArgumentOutOfRangeException(nameof(contrato))
        };
        var vencimento = contrato.PrimeiroVencimento.AddMonths(checked((numeroParcela - 1) * meses));
        if (contrato.DataCancelamento is not null)
            throw new InvalidOperationException("Contrato cancelado nao permite novas cobrancas.");
        ContratoId = contrato.Id;
        Contrato = contrato;
        NumeroParcela = numeroParcela;
        DataVencimento = vencimento;
        Competencia = new DateTime(vencimento.Year, vencimento.Month, 1);
        Valor = contrato.Valor;
    }

    public StatusPagamento SituacaoSemBaixa(DateTime hoje)
        => DataCancelamento is not null ? StatusPagamento.Cancelado
            : hoje.Date > DataVencimento ? StatusPagamento.Vencido : StatusPagamento.Pendente;

    public void Cancelar(DateTime data)
    {
        if (data == default || data.Date < Contrato.DataContratacao)
            throw new ArgumentOutOfRangeException(nameof(data));
        if (DataCancelamento is not null && DataCancelamento != data.Date)
            throw new InvalidOperationException("Cobranca ja cancelada.");
        DataCancelamento = data.Date;
    }
    public void Cancelar(Guid usuarioId, DateTimeOffset instante, string motivo)
    {
        if (DataCancelamento is not null) throw new InvalidOperationException("Cobranca ja cancelada.");
        if (usuarioId == Guid.Empty || string.IsNullOrWhiteSpace(motivo) || motivo.Trim().Length > 500)
            throw new ArgumentException("Dados de cancelamento invalidos.");
        Cancelar(instante.Date);
        CanceladoPorId = usuarioId;
        CanceladoEmUtc = instante.UtcDateTime;
        MotivoCancelamento = motivo.Trim();
    }
}
