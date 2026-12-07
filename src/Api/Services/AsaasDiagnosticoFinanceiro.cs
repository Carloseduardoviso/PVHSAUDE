namespace PVHSAUDE.Api.Services;

/// <summary>
/// Classifica inconsistencias entre registros locais, sem consultar rede nem alterar saldos.
/// Uma classificacao OK nao comprova o estado atual da cobranca no Asaas.
/// </summary>
public sealed record AsaasDiagnosticoFinanceiroVm(string Estado, IReadOnlyList<string> Alertas);

public static class AsaasDiagnosticoFinanceiro
{
    public static AsaasDiagnosticoFinanceiroVm Avaliar(
        string estadoVinculo, string? cobrancaAsaasId, decimal valorCobranca,
        decimal valorMensalidade, DateTime vencimentoCobranca, DateTime vencimentoMensalidade,
        bool existeBaixa, decimal? valorBaixa, string? idBaixa,
        DateTime? confirmadaEmUtc, DateTime? estornadaEmUtc,
        string? eventoConfirmacaoId, string? eventoEstornoId, decimal recebidoManual)
    {
        var alertas = new List<string>();
        if (valorCobranca != valorMensalidade)
            alertas.Add("Valor da cobranca difere do valor da mensalidade.");
        if (vencimentoCobranca.Date != vencimentoMensalidade.Date)
            alertas.Add("Vencimento da cobranca difere do vencimento da mensalidade.");
        if (estadoVinculo == "ReconciliacaoPendente")
            alertas.Add("Resultado da criacao incerto; reconciliar antes de repetir.");
        if (estadoVinculo == "Criada" && string.IsNullOrWhiteSpace(cobrancaAsaasId))
            alertas.Add("Cobranca marcada como criada sem identificador externo.");
        if (existeBaixa)
        {
            if (estadoVinculo != "Criada" || string.IsNullOrWhiteSpace(cobrancaAsaasId) ||
                !string.Equals(idBaixa, cobrancaAsaasId, StringComparison.Ordinal))
                alertas.Add("Baixa associada a cobranca sem identificador externo consistente.");
            if (valorBaixa != valorCobranca)
                alertas.Add("Valor da baixa Asaas diverge do vinculo.");
            if (confirmadaEmUtc is null || string.IsNullOrWhiteSpace(eventoConfirmacaoId))
                alertas.Add("Baixa sem comprovante interno de confirmacao.");
            if (estornadaEmUtc.HasValue != !string.IsNullOrWhiteSpace(eventoEstornoId))
                alertas.Add("Estorno da baixa possui data e evento inconsistentes.");
            if (estornadaEmUtc is null && recebidoManual > 0)
                alertas.Add("Baixa Asaas ativa e pagamento manual coexistem; verificar duplicidade.");
            if (estornadaEmUtc is null && valorCobranca + recebidoManual > valorMensalidade)
                alertas.Add("Recebimentos registrados excedem o valor da mensalidade.");
        }
        return new(alertas.Count == 0 ? "Sem alerta local" : "Revisao necessaria", alertas);
    }
}
