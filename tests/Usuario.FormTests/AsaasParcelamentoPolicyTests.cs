using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;

internal static class AsaasParcelamentoPolicyTests
{
    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException("FAIL: " + message);
        Console.WriteLine("PASS: " + message);
    }

    private static IConfiguration Config(params (string key, string value)[] extra)
    {
        var data = new Dictionary<string, string?>
        {
            ["Asaas:Environment"] = "Sandbox",
            ["Asaas:Parcelamento:Enabled"] = "true"
        };
        foreach (var (key, value) in extra) data[key] = value;
        return new ConfigurationBuilder().AddInMemoryCollection(data).Build();
    }

    private static void DeveFalhar(Action action, string message)
    {
        try { action(); }
        catch (InvalidOperationException) { Console.WriteLine("PASS: " + message); return; }
        throw new InvalidOperationException("FAIL: " + message);
    }

    public static void Run()
    {
        var desligado = Config(("Asaas:Parcelamento:Enabled", "false"));
        Check(AsaasParcelamentoPolicy.Simular(120m, desligado).Count == 0,
            "Parcelamento fica invisivel quando desabilitado.");
        var producao = Config(("Asaas:Environment", "Production"));
        Check(AsaasParcelamentoPolicy.Simular(120m, producao).Count == 0,
            "Parcelamento nao e liberado em Production.");
        var simples = AsaasParcelamentoPolicy.Simular(120m, Config());
        Check(simples.Count == 12 && simples[0].Quantidade == 1 &&
            simples[11].Quantidade == 12 && simples[11].ValorParcela == 10m,
            "Limite inicial de 12 parcelas sem juros.");
        Check(simples.All(x => x.Acrescimo == 0 && x.ValorTotal == 120m &&
            x.ResponsavelTaxas == "Recebedor"),
            "Sem juros e tarifas a cargo do recebedor.");
        var minimo = AsaasParcelamentoPolicy.Simular(120m,
            Config(("Asaas:Parcelamento:ValorMinimoParcela", "30")));
        Check(minimo.Count == 4 && minimo.Last().Quantidade == 4,
            "Valor minimo limita quantidade sem ultrapassar o teto.");
        var arredondado = AsaasParcelamentoPolicy.Simular(100m, Config());
        var tres = arredondado.Single(x => x.Quantidade == 3);
        Check(tres.ValorParcela == 33.33m && tres.ValorUltimaParcela == 33.34m &&
            tres.ValorParcela * 2 + tres.ValorUltimaParcela == tres.ValorTotal,
            "Ultima parcela absorve centavo residual.");
        var juros = AsaasParcelamentoPolicy.Simular(100m,
            Config(("Asaas:Parcelamento:MaximoParcelas", "3"),
                ("Asaas:Parcelamento:ModoJuros", "ComJuros"),
                ("Asaas:Parcelamento:JurosPercentuais:2", "2.5"),
                ("Asaas:Parcelamento:JurosPercentuais:3", "5")));
        Check(juros.Count == 3 && juros[0].ValorTotal == 100m &&
            juros[1].ValorTotal == 102.50m && juros[2].ValorTotal == 105m &&
            juros[2].Acrescimo == 5m,
            "Acrescimo explicito por numero de parcelas sem inventar tarifa Asaas.");
        DeveFalhar(() => AsaasParcelamentoPolicy.Simular(100m,
            Config(("Asaas:Parcelamento:MaximoParcelas", "13"))),
            "Limite inseguro e rejeitado.");
        DeveFalhar(() => AsaasParcelamentoPolicy.Simular(100m,
            Config(("Asaas:Parcelamento:ModoJuros", "ComJuros"))),
            "Juros sem tabela completa impedem a cotacao.");
        DeveFalhar(() => AsaasParcelamentoPolicy.Simular(100m,
            Config(("Asaas:Parcelamento:ResponsavelTaxas", "Comprador"))),
            "Repasse de tarifas sem homologacao bloqueado.");
        DeveFalhar(() => AsaasParcelamentoPolicy.Simular(100m,
            Config(("Asaas:Parcelamento:ResponsavelTaxas", "Comprador"),
                ("Asaas:Parcelamento:RepasseTaxasHomologado", "true"))),
            "Repasse sem percentuais e tarifa fixa configurados falha fechado.");
        var tarifa = AsaasParcelamentoPolicy.Simular(100m,
            Config(("Asaas:Parcelamento:ResponsavelTaxas", "Comprador"),
                ("Asaas:Parcelamento:RepasseTaxasHomologado", "true"),
                ("Asaas:Parcelamento:MaximoParcelas", "2"),
                ("Asaas:Parcelamento:TarifaPercentual:1", "5"),
                ("Asaas:Parcelamento:TarifaFixa:1", "1.5"),
                ("Asaas:Parcelamento:TarifaPercentual:2", "5"),
                ("Asaas:Parcelamento:TarifaFixa:2", "1.5")));
        Check(tarifa.Count == 2 && tarifa[0].ValorTotal == 106.84m &&
            tarifa[1].ValorTotal == 106.84m && tarifa[1].ResponsavelTaxas == "Comprador",
            "Repasse homologado usa gross-up da tarifa configurada, sem valor inventado.");
        Check(tarifa[1].ValorTarifas == 6.84m &&
            tarifa[1].ValorJuros == 0m &&
            tarifa[1].PercentualTarifa == 5m &&
            tarifa[1].TarifaFixa == 1.50m,
            "Componentes de repasse separados do valor original sem taxas inventadas.");
        var comJurosETarifas = AsaasParcelamentoPolicy.Simular(100m,
            Config(("Asaas:Parcelamento:ResponsavelTaxas", "Comprador"),
                ("Asaas:Parcelamento:RepasseTaxasHomologado", "true"),
                ("Asaas:Parcelamento:ModoJuros", "ComJuros"),
                ("Asaas:Parcelamento:MaximoParcelas", "2"),
                ("Asaas:Parcelamento:JurosPercentuais:2", "2.5"),
                ("Asaas:Parcelamento:TarifaPercentual:1", "5"),
                ("Asaas:Parcelamento:TarifaFixa:1", "1.50"),
                ("Asaas:Parcelamento:TarifaPercentual:2", "5"),
                ("Asaas:Parcelamento:TarifaFixa:2", "1.50")));
        var comRepasse = comJurosETarifas.Single(x => x.Quantidade == 2);
        Check(comRepasse.ValorJuros == 2.50m && comRepasse.ValorTarifas == 6.97m &&
            comRepasse.ValorTotal == 109.47m &&
            comRepasse.ValorTotal == 100m + comRepasse.ValorJuros + comRepasse.ValorTarifas &&
            comRepasse.ValorParcela + comRepasse.ValorUltimaParcela == comRepasse.ValorTotal,
            "Juros, gross-up homologado e residual em centavos fecham exatamente.");
        DeveFalhar(() => AsaasParcelamentoPolicy.Simular(100m,
            Config(("Asaas:Parcelamento:MaximoParcelas", "2"),
                ("Asaas:Parcelamento:ModoJuros", "ComJuros"),
                ("Asaas:Parcelamento:JurosPercentuais:2", "1,5"))),
            "Percentual com separador ambiguo e rejeitado.");
        DeveFalhar(() => AsaasParcelamentoPolicy.Simular(100m,
            Config(("Asaas:Parcelamento:MaximoParcelas", "2"),
                ("Asaas:Parcelamento:ModoJuros", "ComJuros"),
                ("Asaas:Parcelamento:JurosPercentuais:2", "2.12345"))),
            "Taxa com precisao excessiva e rejeitada.");
        DeveFalhar(() => AsaasParcelamentoPolicy.Simular(100m,
            Config(("Asaas:Parcelamento:ResponsavelTaxas", "Comprador"),
                ("Asaas:Parcelamento:RepasseTaxasHomologado", "true"),
                ("Asaas:Parcelamento:MaximoParcelas", "2"),
                ("Asaas:Parcelamento:TarifaPercentual:1", "5"),
                ("Asaas:Parcelamento:TarifaFixa:1", "1.555"),
                ("Asaas:Parcelamento:TarifaPercentual:2", "5"),
                ("Asaas:Parcelamento:TarifaFixa:2", "1.5"))),
            "Tarifa fixa com mais de dois decimais e rejeitada.");
        DeveFalhar(() => AsaasParcelamentoPolicy.Simular(100m,
            Config(("Asaas:Parcelamento:ResponsavelTaxas", "Comprador"),
                ("Asaas:Parcelamento:RepasseTaxasHomologado", "true"),
                ("Asaas:Parcelamento:MaximoParcelas", "2"),
                ("Asaas:Parcelamento:TarifaPercentual:1", "5,0"),
                ("Asaas:Parcelamento:TarifaFixa:1", "1.50"),
                ("Asaas:Parcelamento:TarifaPercentual:2", "5"),
                ("Asaas:Parcelamento:TarifaFixa:2", "1.5"))),
            "Tarifa percentual com formatacao ambigua e rejeitada.");
    }
}
