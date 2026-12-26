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
    // Snapshot comercial opcional; registros legados permanecem avulsos por padrao.
    public int QuantidadeParcelas { get; private set; } = 1;
    public decimal ValorOriginal { get; private set; }
    public string? VersaoPoliticaParcelamento { get; private set; }
    public string? ParcelamentoAsaasId { get; private set; }

    public void ConfigurarParcelamento(int quantidade, decimal valorOriginal, decimal valorFinal,
        string versaoPolitica)
    {
        if (Estado != "Pendente" || CobrancaAsaasId is not null || ParcelamentoAsaasId is not null ||
            QuantidadeParcelas != 1 || VersaoPoliticaParcelamento is not null)
            throw new InvalidOperationException("Parcelamento so pode ser definido antes da primeira tentativa.");
        if (Meio != "CREDIT_CARD" || quantidade is < 2 or > 12 ||
            valorOriginal <= 0 || valorFinal < valorOriginal ||
            decimal.Round(valorOriginal, 2) != valorOriginal ||
            decimal.Round(valorFinal, 2) != valorFinal ||
            string.IsNullOrWhiteSpace(versaoPolitica) || versaoPolitica.Length > 80)
            throw new ArgumentException("Proposta de parcelamento invalida.");
        QuantidadeParcelas = quantidade;
        ValorOriginal = valorOriginal;
        Valor = valorFinal;
        VersaoPoliticaParcelamento = versaoPolitica;
        AtualizadoEmUtc = DateTime.UtcNow;
    }

    public void VincularParcelamentoAsaas(string parcelamentoId)
    {
        if (QuantidadeParcelas <= 1 || CobrancaAsaasId is null || Estado != "Criada")
            throw new InvalidOperationException("Cobranca parcelada deve estar vinculada antes do grupo.");
        if (string.IsNullOrWhiteSpace(parcelamentoId) || parcelamentoId.Length > 100 ||
            !parcelamentoId.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'))
            throw new ArgumentException("Identificador de parcelamento invalido.");
        if (ParcelamentoAsaasId is not null && ParcelamentoAsaasId != parcelamentoId)
            throw new InvalidOperationException("Identificador de parcelamento nao pode ser substituido.");
        ParcelamentoAsaasId = parcelamentoId;
        AtualizadoEmUtc = DateTime.UtcNow;
    }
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
        ValorOriginal = valor;
        Vencimento = vencimento.Date;
        Meio = meio;
    }

    /// <summary>Cria uma nova intencao segregada; nao migra ou reclassifica o legado.</summary>
    public static AsaasCobrancaVinculo CriarParaAmbiente(string ambiente, Guid solicitacaoId,
        Guid? mensalidadeId, Guid? intencaoVendaId, decimal valor, DateTime vencimento, string meio)
    {
        if (ambiente is not ("Sandbox" or "Production"))
            throw new ArgumentException("Ambiente Asaas invalido.", nameof(ambiente));
        return new AsaasCobrancaVinculo(solicitacaoId, mensalidadeId, intencaoVendaId, valor, vencimento, meio)
        { AmbienteAsaas = ambiente };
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
