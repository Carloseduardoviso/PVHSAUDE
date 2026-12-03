using PVHSAUDE.Domain.Enuns;

namespace PVHSAUDE.Domain.Entities;

public class Contrato
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public string Numero { get; private set; } = string.Empty;
    public Guid BeneficiarioId { get; private set; }
    public Beneficiario Beneficiario { get; private set; } = null!;
    public Guid PlanoId { get; private set; }
    public Plano Plano { get; private set; } = null!;
    public decimal Valor { get; private set; }
    public Periodicidade Periodicidade { get; private set; }
    public DateTime DataContratacao { get; private set; }
    public DateTime? DataCancelamento { get; private set; }
    public DateTime PrimeiroVencimento { get; private set; }

    private Contrato() { }

    public Contrato(string numero, Guid beneficiarioId, Guid planoId, decimal valor,
        Periodicidade periodicidade, DateTime contratacao, DateTime primeiroVencimento)
    {
        if (string.IsNullOrWhiteSpace(numero) || numero.Trim().Length > 50)
            throw new ArgumentException("Numero de contrato invalido.", nameof(numero));
        if (beneficiarioId == Guid.Empty) throw new ArgumentException("Beneficiario obrigatorio.", nameof(beneficiarioId));
        if (planoId == Guid.Empty) throw new ArgumentException("Plano obrigatorio.", nameof(planoId));
        if (valor < 0 || valor > 9999999999999999.99m || decimal.Round(valor, 2) != valor)
            throw new ArgumentOutOfRangeException(nameof(valor));
        if (!Enum.IsDefined(periodicidade)) throw new ArgumentOutOfRangeException(nameof(periodicidade));
        if (contratacao == default || primeiroVencimento.Date < contratacao.Date)
            throw new ArgumentException("Datas do contrato invalidas.");
        Numero = numero.Trim();
        BeneficiarioId = beneficiarioId;
        PlanoId = planoId;
        Valor = valor;
        Periodicidade = periodicidade;
        DataContratacao = contratacao.Date;
        PrimeiroVencimento = primeiroVencimento.Date;
    }

    public void Cancelar(DateTime data)
    {
        if (data.Date < DataContratacao) throw new ArgumentOutOfRangeException(nameof(data));
        if (DataCancelamento is not null && DataCancelamento != data.Date)
            throw new InvalidOperationException("Contrato ja cancelado.");
        DataCancelamento = data.Date;
    }
}
