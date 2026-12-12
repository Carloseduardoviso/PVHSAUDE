namespace PVHSAUDE.Domain.Entities;

/// <summary>
/// Intencao duravel de assinatura do Sandbox. Nunca constitui prova de pagamento.
/// Estados locais nao acionam PUT/DELETE remoto automaticamente.
/// </summary>
public sealed class AsaasAssinaturaControle
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid ContratoId { get; private set; }
    public string AmbienteAsaas { get; private set; } = "Sandbox";
    public string ReferenciaExterna { get; private set; } = "";
    public string? AssinaturaAsaasId { get; private set; }
    public string ClienteAsaasId { get; private set; } = "";
    public string Ciclo { get; private set; } = "";
    public decimal Valor { get; private set; }
    public DateTime PrimeiroVencimento { get; private set; }
    public string Estado { get; private set; } = "Preparada";
    public DateTime CriadoEmUtc { get; private set; } = DateTime.UtcNow;
    public DateTime? TentativaRemotaEmUtc { get; private set; }
    public DateTime? VinculadoEmUtc { get; private set; }
    public DateTime? CanceladoEmUtc { get; private set; }
    public string? JustificativaCancelamento { get; private set; }
    public Guid? ResponsavelCancelamentoId { get; private set; }

    private AsaasAssinaturaControle() { }

    public AsaasAssinaturaControle(Guid contratoId, string clienteId,
        string ciclo, decimal valor, DateTime primeiroVencimento)
    {
        if (contratoId == Guid.Empty)
            throw new ArgumentException("Contrato invalido.", nameof(contratoId));
        if (string.IsNullOrWhiteSpace(clienteId) || clienteId.Length > 100 ||
            !clienteId.All(x => char.IsAsciiLetterOrDigit(x) || x is '_' or '-'))
            throw new ArgumentException("Cliente Asaas invalido.", nameof(clienteId));
        if (ciclo is not ("MONTHLY" or "QUARTERLY" or "SEMIANNUALLY" or "YEARLY"))
            throw new ArgumentException("Ciclo Asaas nao suportado.", nameof(ciclo));
        if (valor <= 0m || decimal.Round(valor, 2) != valor)
            throw new ArgumentOutOfRangeException(nameof(valor));
        if (primeiroVencimento == default)
            throw new ArgumentOutOfRangeException(nameof(primeiroVencimento));

        ContratoId = contratoId;
        ClienteAsaasId = clienteId;
        Ciclo = ciclo;
        Valor = valor;
        PrimeiroVencimento = primeiroVencimento.Date;
        ReferenciaExterna = "pvh-sub-" + contratoId.ToString("N");
    }

    public void MarcarTentativaRemota()
    {
        if (Estado != "Preparada" || TentativaRemotaEmUtc.HasValue)
            throw new InvalidOperationException("Tentativa Asaas ja preparada; exige conciliacao.");
        Estado = "ReconciliacaoPendente";
        TentativaRemotaEmUtc = DateTime.UtcNow;
    }

    public void VincularRemoto(string id)
    {
        if (Estado is not ("ReconciliacaoPendente" or "Vinculada") ||
            !TentativaRemotaEmUtc.HasValue ||
            string.IsNullOrWhiteSpace(id) || id.Length > 100 ||
            !id.All(x => char.IsAsciiLetterOrDigit(x) || x is '_' or '-'))
            throw new InvalidOperationException("Vinculo remoto Asaas invalido.");
        if (AssinaturaAsaasId is not null && AssinaturaAsaasId != id)
            throw new InvalidOperationException("Assinatura vinculada nao pode ser substituida.");
        AssinaturaAsaasId = id;
        Estado = "Vinculada";
        VinculadoEmUtc ??= DateTime.UtcNow;
    }

    public void RegistrarCancelamentoLocal(Guid responsavelId, string justificativa)
    {
        if (responsavelId == Guid.Empty || string.IsNullOrWhiteSpace(justificativa) ||
            justificativa.Trim().Length is < 12 or > 500 ||
            justificativa.Any(char.IsControl))
            throw new ArgumentException("Justificativa ou responsavel invalido.");

        // Se houve tentativa de criacao remota, cancelar apenas apos
        // prova autenticada e fluxo supervisionado especifico.
        if (TentativaRemotaEmUtc.HasValue || AssinaturaAsaasId is not null ||
            Estado != "Preparada")
            throw new InvalidOperationException(
                "Assinatura potencialmente remota exige conciliacao e cancelamento no Asaas.");

        Estado = "CanceladaLocalmente";
        CanceladoEmUtc = DateTime.UtcNow;
        JustificativaCancelamento = justificativa.Trim();
        ResponsavelCancelamentoId = responsavelId;
    }
}
