namespace PVHSAUDE.Domain.Entities;

/// <summary>
/// Livro financeiro exclusivo da integracao Asaas. A chave e a cobranca externa,
/// nao o evento, porque a mesma cobranca pode emitir diversos webhooks.
/// </summary>
public sealed class AsaasBaixaFinanceira
{
    // Registro legado pertence apenas ao Sandbox; nao converter automaticamente em producao.
    public string AmbienteAsaas { get; private set; } = "Sandbox";
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid AsaasCobrancaVinculoId { get; private set; }
    public Guid? MensalidadeId { get; private set; }
    public Guid? IntencaoVendaId { get; private set; }
    public string CobrancaAsaasId { get; private set; } = "";
    public string EventoConfirmacaoId { get; private set; } = "";
    public decimal Valor { get; private set; }
    public string Meio { get; private set; } = "";
    public DateTime ConfirmadoEmUtc { get; private set; } = DateTime.UtcNow;
    public string? EventoEstornoId { get; private set; }
    public DateTime? EstornadoEmUtc { get; private set; }

    private AsaasBaixaFinanceira() { }

    public AsaasBaixaFinanceira(AsaasCobrancaVinculo cobranca,string eventoConfirmacaoId)
        :this(cobranca,eventoConfirmacaoId,"Sandbox") {}

    public static AsaasBaixaFinanceira CriarProduction(AsaasCobrancaVinculo cobranca,string eventoConfirmacaoId)
        =>new(cobranca,eventoConfirmacaoId,"Production");

    private AsaasBaixaFinanceira(AsaasCobrancaVinculo cobranca,string eventoConfirmacaoId,string ambiente)
    {
        ArgumentNullException.ThrowIfNull(cobranca);
        cobranca.ExigirAmbiente(ambiente); AmbienteAsaas=ambiente;
        if (cobranca.Estado != "Criada" || string.IsNullOrWhiteSpace(cobranca.CobrancaAsaasId) ||
            string.IsNullOrWhiteSpace(eventoConfirmacaoId) || eventoConfirmacaoId.Length > 150)
            throw new ArgumentException("Cobranca ou comprovante de confirmacao invalido.");
        AsaasCobrancaVinculoId = cobranca.Id;
        MensalidadeId = cobranca.MensalidadeId;
        IntencaoVendaId = cobranca.IntencaoVendaId;
        CobrancaAsaasId = cobranca.CobrancaAsaasId;
        EventoConfirmacaoId = eventoConfirmacaoId;
        Valor = cobranca.Valor;
        Meio = cobranca.Meio;
    }

    public void ExigirAmbiente(string ambiente)
    {
        if (!string.Equals(AmbienteAsaas, ambiente, StringComparison.Ordinal))
            throw new InvalidOperationException("Baixa Asaas pertence a outro ambiente.");
    }

    public void Estornar(string eventoEstornoId)
    {
        if (string.IsNullOrWhiteSpace(eventoEstornoId) || eventoEstornoId.Length > 150)
            throw new ArgumentException("Evento de estorno invalido.", nameof(eventoEstornoId));
        if (EstornadoEmUtc is not null)
            throw new InvalidOperationException("Baixa ja estornada.");
        EventoEstornoId = eventoEstornoId;
        EstornadoEmUtc = DateTime.UtcNow;
    }
}
