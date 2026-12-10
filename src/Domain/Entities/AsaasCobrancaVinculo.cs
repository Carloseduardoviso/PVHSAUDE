namespace PVHSAUDE.Domain.Entities;

/// <summary>Registro persistente da intencao de cobrar, antes de qualquer chamada externa.</summary>
public sealed class AsaasCobrancaVinculo
{
    // Registro legado pertence apenas ao Sandbox; nao converter automaticamente em producao.
    public string AmbienteAsaas { get; private set; } = "Sandbox";
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid SolicitacaoId { get; private set; }
    public Guid? MensalidadeId { get; private set; }
    public Guid? IntencaoVendaId { get; private set; }
    public string? CobrancaAsaasId { get; private set; }
    public string ReferenciaExterna { get; private set; } = "";
    public decimal Valor { get; private set; }
    public DateTime Vencimento { get; private set; }
    public string Meio { get; private set; } = "";
    public string Estado { get; private set; } = "Pendente";
    public DateTime CriadoEmUtc { get; private set; } = DateTime.UtcNow;
    public DateTime? AtualizadoEmUtc { get; private set; }

    private AsaasCobrancaVinculo() { }

    public AsaasCobrancaVinculo(Guid solicitacaoId, Guid? mensalidadeId, Guid? intencaoVendaId,
        decimal valor, DateTime vencimento, string meio)
    {
        if (solicitacaoId == Guid.Empty ||
            (mensalidadeId.HasValue && mensalidadeId != Guid.Empty) ==
            (intencaoVendaId.HasValue && intencaoVendaId != Guid.Empty))
            throw new ArgumentException("Origem da cobranca invalida.");
        if (valor <= 0 || decimal.Round(valor, 2) != valor)
            throw new ArgumentOutOfRangeException(nameof(valor));
        if (vencimento == default) throw new ArgumentOutOfRangeException(nameof(vencimento));
        if (meio is not ("PIX" or "BOLETO" or "CREDIT_CARD"))
            throw new ArgumentException("Meio de pagamento invalido.", nameof(meio));
        SolicitacaoId = solicitacaoId;
        MensalidadeId = mensalidadeId;
        IntencaoVendaId = intencaoVendaId;
        ReferenciaExterna = "pvh-" + solicitacaoId.ToString("N");
        Valor = valor;
        Vencimento = vencimento.Date;
        Meio = meio;
    }

    public void ExigirAmbiente(string ambiente)
    {
        if (!string.Equals(AmbienteAsaas, ambiente, StringComparison.Ordinal))
            throw new InvalidOperationException("Cobranca Asaas pertence a outro ambiente.");
    }

    public void MarcarResultadoIncerto()
    {
        if (Estado != "Pendente") throw new InvalidOperationException("Estado invalido para reconciliacao.");
        Estado = "ReconciliacaoPendente";
        AtualizadoEmUtc = DateTime.UtcNow;
    }

    public void VincularCobranca(string cobrancaAsaasId)
    {
        if (string.IsNullOrWhiteSpace(cobrancaAsaasId) || cobrancaAsaasId.Length > 100)
            throw new ArgumentException("Identificador do Asaas invalido.", nameof(cobrancaAsaasId));
        if (CobrancaAsaasId is not null && CobrancaAsaasId != cobrancaAsaasId)
            throw new InvalidOperationException("Cobranca externa ja vinculada. Exige reconciliacao.");
        if (Estado is not ("Pendente" or "ReconciliacaoPendente" or "Criada"))
            throw new InvalidOperationException("Cobranca nao pode ser substituida.");
        CobrancaAsaasId = cobrancaAsaasId.Trim();
        Estado = "Criada";
        AtualizadoEmUtc = DateTime.UtcNow;
    }
}
