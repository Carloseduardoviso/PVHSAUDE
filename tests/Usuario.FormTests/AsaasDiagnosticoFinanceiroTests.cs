using PVHSAUDE.Api.Services;

internal static class AsaasDiagnosticoFinanceiroTests
{
    private static void Check(bool condicao, string titulo)
    {
        if (!condicao) throw new Exception("FAIL: " + titulo);
        Console.WriteLine("PASS: " + titulo);
    }
    public static void Run()
    {
        var vencimento = new DateTime(2026, 12, 20);
        AsaasDiagnosticoFinanceiroVm Avaliar(string estado = "Criada", string? id = "pay_teste",
            decimal valor = 100m, decimal valorMensalidade = 100m, DateTime? vencimentoCobranca = null,
            bool baixa = true, decimal? valorBaixa = 100m, string? idBaixa = "pay_teste",
            DateTime? confirmado = null, DateTime? estornado = null,
            string? evento = "evt_confirmado", string? eventoEstorno = null, decimal manual = 0m)
            => AsaasDiagnosticoFinanceiro.Avaliar(estado, id, valor, valorMensalidade,
                vencimentoCobranca ?? vencimento, vencimento, baixa, valorBaixa, idBaixa,
                confirmado ?? vencimento, estornado, evento, eventoEstorno, manual);
        Check(Avaliar().Alertas.Count == 0, "Cobranca confirmada consistente sem alertas locais");
        Check(Avaliar(valor: 110m).Alertas.Any(x => x.Contains("valor da mensalidade", StringComparison.OrdinalIgnoreCase)), "Valor divergente destacado");
        Check(Avaliar(vencimentoCobranca: vencimento.AddDays(1)).Alertas.Any(x => x.Contains("Vencimento")), "Vencimento divergente destacado");
        Check(Avaliar(estado: "ReconciliacaoPendente", baixa: false, valorBaixa: null, evento: null).Alertas.Any(x => x.Contains("incerto")), "Resultado incerto exige reconciliacao");
        Check(Avaliar(id: null, baixa: false, valorBaixa: null, evento: null).Alertas.Any(x => x.Contains("identificador externo")), "Vinculo criado sem ID detectado");
        Check(Avaliar(idBaixa: "pay_outra").Alertas.Any(x => x.Contains("identificador externo")), "Baixa com cobranca externa divergente");
        Check(Avaliar(valorBaixa: 90m).Alertas.Any(x => x.Contains("Valor da baixa")), "Baixa com valor divergente");
        Check(Avaliar(evento: null).Alertas.Any(x => x.Contains("comprovante")), "Confirmacao sem evento detectada");
        Check(Avaliar(estornado: vencimento.AddDays(1)).Alertas.Any(x => x.Contains("data e evento")), "Estorno sem identificador de evento detectado");
        Check(Avaliar(eventoEstorno: "evt_sem_data").Alertas.Any(x => x.Contains("data e evento")), "Evento de estorno sem data detectado");
        Check(Avaliar(manual: 20m).Alertas.Any(x => x.Contains("coexistem")), "Baixa externa e manual simultaneas sinalizadas");
        Check(Avaliar(manual: 20m).Alertas.Any(x => x.Contains("excedem")), "Recebimentos acima do valor sinalizados");
        Check(!Avaliar(estornado: vencimento.AddDays(1), eventoEstorno: "evt_estorno", manual: 20m).Alertas.Any(x => x.Contains("coexistem")), "Baixa estornada nao soma como recebimento ativo");
        Check(Avaliar(baixa: false, valorBaixa: null, evento: null).Alertas.Count == 0, "Vinculo criado sem baixa nao equivale a pagamento confirmado");
    }
}
