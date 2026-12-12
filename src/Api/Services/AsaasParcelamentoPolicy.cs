using Microsoft.Extensions.Configuration;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Cotacao de parcelamento para o checkout hospedado.
/// Nao autoriza cobrar, nao usa valores informados pelo navegador, nem altera a baixa financeira.
/// </summary>
public sealed record AsaasOpcaoParcela(
    int Quantidade, decimal ValorTotal, decimal ValorParcela, decimal ValorUltimaParcela,
    decimal Acrescimo, decimal PercentualAcrescimo, string ResponsavelTaxas,
    decimal ValorJuros = 0m, decimal ValorTarifas = 0m,
    decimal PercentualTarifa = 0m, decimal TarifaFixa = 0m);

public static class AsaasParcelamentoPolicy
{
    public const int MaximoSeguroInicial = 12;
    public static bool Habilitado(IConfiguration config) =>
        config.GetValue<bool>("Asaas:Parcelamento:Enabled") &&
        string.Equals(config["Asaas:Environment"], "Sandbox", StringComparison.Ordinal);

    public static IReadOnlyList<AsaasOpcaoParcela> Simular(decimal valorBase, IConfiguration config)
    {
        if (!Habilitado(config)) return [];
        if (valorBase <= 0 || decimal.Round(valorBase, 2) != valorBase)
            throw new ArgumentOutOfRangeException(nameof(valorBase), "Valor base deve ter duas casas decimais.");

        int maximo = config.GetValue("Asaas:Parcelamento:MaximoParcelas", 12);
        decimal minimo = config.GetValue("Asaas:Parcelamento:ValorMinimoParcela", 5m);
        string responsavel = config["Asaas:Parcelamento:ResponsavelTaxas"] ?? "Recebedor";
        string modo = config["Asaas:Parcelamento:ModoJuros"] ?? "SemJuros";

        if (maximo < 1 || maximo > MaximoSeguroInicial)
            throw new InvalidOperationException("Limite de parcelas fora da faixa segura (1 a 12).");
        if (minimo < 1m || decimal.Round(minimo, 2) != minimo)
            throw new InvalidOperationException("Valor minimo de parcela invalido.");
        if (responsavel is not ("Recebedor" or "Comprador"))
            throw new InvalidOperationException("Responsavel pelas taxas invalido.");
        if (modo is not ("SemJuros" or "ComJuros"))
            throw new InvalidOperationException("Modo de juros invalido.");

        // Taxas reais da operadora nao sao conhecidas a partir do valor bruto.
        // Na ausencia de acordo e tabela de taxas homologada, nao repassar taxas ao cliente.
        if (responsavel == "Comprador" && !config.GetValue<bool>("Asaas:Parcelamento:RepasseTaxasHomologado"))
            throw new InvalidOperationException("Repasse das taxas ao comprador exige homologacao e tabela de tarifas.");

        var ofertas = new List<AsaasOpcaoParcela>();
        for (int n = 1; n <= maximo; n++)
        {
            decimal taxa = 0m;
            if (n > 1 && modo == "ComJuros")
            {
                var informada = config[$"Asaas:Parcelamento:JurosPercentuais:{n}"];
                if (string.IsNullOrWhiteSpace(informada) ||
                    !decimal.TryParse(informada, System.Globalization.NumberStyles.AllowDecimalPoint,
                        System.Globalization.CultureInfo.InvariantCulture, out taxa) ||
                    taxa < 0m || taxa > 100m || decimal.Round(taxa, 4) != taxa)
                    throw new InvalidOperationException($"Taxa de juros para {n} parcelas nao homologada.");
            }
            // Valores monetarios e tarifas contabilizados em centavos.
            var valorComJuros = decimal.Round(valorBase * (1m + taxa / 100m),
                2, MidpointRounding.AwayFromZero);
            decimal total = valorComJuros;
            decimal percentualTarifa = 0m;
            decimal taxaFixa = 0m;
            if (responsavel == "Comprador")
            {
                // O Asaas nao fornece tarifas contratadas nesta cotacao: exigir uma
                // tabela previamente homologada para cada quantidade de parcelas.
                string? percentual = config[$"Asaas:Parcelamento:TarifaPercentual:{n}"];
                string? fixa = config[$"Asaas:Parcelamento:TarifaFixa:{n}"];
                if (!decimal.TryParse(percentual, System.Globalization.NumberStyles.AllowDecimalPoint,
                        System.Globalization.CultureInfo.InvariantCulture, out percentualTarifa) ||
                    !decimal.TryParse(fixa, System.Globalization.NumberStyles.AllowDecimalPoint,
                        System.Globalization.CultureInfo.InvariantCulture, out taxaFixa) ||
                    percentualTarifa < 0m || percentualTarifa >= 30m ||
                    taxaFixa < 0m || taxaFixa > 100m ||
                    decimal.Round(percentualTarifa, 4) != percentualTarifa ||
                    decimal.Round(taxaFixa, 2) != taxaFixa)
                    throw new InvalidOperationException($"Tabela de tarifas nao homologada para {n} parcelas.");
                // Gross-up: o desconto percentual incide sobre o valor total cobrado.
                total = (valorComJuros + taxaFixa) / (1m - percentualTarifa / 100m);
            }
            total = decimal.Round(total, 2, MidpointRounding.AwayFromZero);
            decimal valorParcela = decimal.Floor((total / n) * 100m) / 100m;
            decimal ultima = total - valorParcela * (n - 1);
            if (valorParcela < minimo) continue;
            ofertas.Add(new AsaasOpcaoParcela(n, total, valorParcela, ultima,
                total - valorBase, taxa, responsavel,
                valorComJuros - valorBase, total - valorComJuros,
                percentualTarifa, taxaFixa));
        }
        return ofertas;
    }
}
