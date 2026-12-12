namespace PVHSAUDE.Domain.Entities;

/// <summary>
/// Livro individual de parcelas Asaas. Nao representa quitação da adesao.
/// Estados financeiros sao registrados sem apagar os eventos anteriores.
/// </summary>
public sealed class AsaasParcelaControle
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid AsaasCobrancaVinculoId { get; private set; }
    public string AmbienteAsaas { get; private set; } = "Sandbox";
    public string ParcelamentoAsaasId { get; private set; } = "";
    public string PagamentoAsaasId { get; private set; } = "";
    public int Numero { get; private set; }
    public decimal Valor { get; private set; }
    public string Estado { get; private set; } = "Pendente";
    public string? EventoConfirmacaoId { get; private set; }
    public string? EventoEstornoId { get; private set; }
    public string? EventoChargebackId { get; private set; }
    public DateTime CriadoEmUtc { get; private set; } = DateTime.UtcNow;
    public DateTime? ConfirmadoEmUtc { get; private set; }
    public DateTime? EstornadoEmUtc { get; private set; }
    public DateTime? ChargebackEmUtc { get; private set; }

    private AsaasParcelaControle() { }

    public AsaasParcelaControle(AsaasCobrancaVinculo cobranca, string pagamentoId,
        int numero, decimal valor)
    {
        ArgumentNullException.ThrowIfNull(cobranca);
        if (cobranca.AmbienteAsaas != "Sandbox" ||
            cobranca.Estado != "Criada" ||
            cobranca.QuantidadeParcelas <= 1 ||
            string.IsNullOrWhiteSpace(cobranca.ParcelamentoAsaasId))
            throw new InvalidOperationException("Grupo parcelado nao validado.");
        if (numero < 1 || numero > cobranca.QuantidadeParcelas ||
            valor <= 0 || decimal.Round(valor, 2) != valor)
            throw new ArgumentException("Numero ou valor de parcela invalido.");
        if (string.IsNullOrWhiteSpace(pagamentoId) || pagamentoId.Length > 100 ||
            !pagamentoId.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'))
            throw new ArgumentException("ID remoto da parcela invalido.");
        AsaasCobrancaVinculoId = cobranca.Id;
        ParcelamentoAsaasId = cobranca.ParcelamentoAsaasId;
        PagamentoAsaasId = pagamentoId;
        Numero = numero;
        Valor = valor;
    }

    public void Confirmar(string eventoId)
    {
        ValidarEvento(eventoId);
        if (Estado == "Recebida" && EventoConfirmacaoId == eventoId) return;
        if (Estado != "Pendente")
            throw new InvalidOperationException("Parcela nao pode ser confirmada neste estado.");
        Estado = "Recebida";
        EventoConfirmacaoId = eventoId;
        ConfirmadoEmUtc = DateTime.UtcNow;
    }

    public void Estornar(string eventoId)
    {
        ValidarEvento(eventoId);
        if (Estado == "Estornada" && EventoEstornoId == eventoId) return;
        if (Estado != "Recebida")
            throw new InvalidOperationException("Somente parcela recebida pode ser estornada.");
        Estado = "Estornada";
        EventoEstornoId = eventoId;
        EstornadoEmUtc = DateTime.UtcNow;
    }

    public void RegistrarChargeback(string eventoId)
    {
        ValidarEvento(eventoId);
        if (Estado == "Chargeback" && EventoChargebackId == eventoId) return;
        if (Estado is not ("Recebida" or "Pendente"))
            throw new InvalidOperationException("Chargeback invalido para o estado da parcela.");
        Estado = "Chargeback";
        EventoChargebackId = eventoId;
        ChargebackEmUtc = DateTime.UtcNow;
    }

    public void ExigirAmbiente(string ambiente)
    {
        if (AmbienteAsaas != ambiente)
            throw new InvalidOperationException("Parcela pertence a outro ambiente.");
    }

    private static void ValidarEvento(string? evento)
    {
        if (string.IsNullOrWhiteSpace(evento) || evento.Length > 150)
            throw new ArgumentException("Identificador de evento invalido.");
    }
}
