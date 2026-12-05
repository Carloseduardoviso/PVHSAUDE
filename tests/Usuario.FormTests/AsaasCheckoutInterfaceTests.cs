internal static class AsaasCheckoutInterfaceTests
{
    public static void Run()
    {
        static void Check(bool value, string descricao)
        {
            if (!value) throw new Exception("FAIL: " + descricao);
            Console.WriteLine("PASS: " + descricao);
        }
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../src/Web"));
        var view = File.ReadAllText(Path.Combine(root, "Views", "Carteirinha", "Index.cshtml"));
        var js = File.ReadAllText(Path.Combine(root, "wwwroot", "js", "carteirinha.js"));
        foreach (var meio in new[] { "Pix", "Boleto", "Cartão de crédito" })
            Check(view.Contains("name=\"pagamento\" value=\"" + meio + "\""),
                "Opcao de pagamento preparada: " + meio);
        Check(view.Contains("id=\"carteirinha-pagamento-indisponivel\"") &&
              view.Contains("homologação"), "Pagamento em homologacao aparece claramente");
        Check(!view.Contains("68.895.181/0001-03") &&
              !view.Contains("id=\"copiar-pix\""), "Chave Pix manual removida do checkout");
        Check(!js.Contains("registrarIntencaoVenda") && !js.Contains("/Carteirinha/CriarIntencao") &&
              !js.Contains("copiar-pix"), "Selecao de pagamento nao cria pedido nem copia Pix indevido");
        Check(js.Contains("input[name=pagamento]:checked") &&
              js.Contains("summary-payment"), "Revisao usa selecao real do meio de pagamento");
        Check(!view.Contains("type=\"password\"") && !view.Contains("name=\"numeroCartao\""),
            "Checkout nao coleta dados sensiveis de cartao");
    }
}
