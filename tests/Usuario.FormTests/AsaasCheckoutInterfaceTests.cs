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
        var jsPublico = File.ReadAllText(Path.Combine(root, "wwwroot", "js", "carteirinha-checkout.js"));
        var controlador = File.ReadAllText(Path.Combine(root, "Controllers", "CarteirinhaController.cs"));
        Check(controlador.Contains("CheckoutDisponivelAsync(cancellationToken,ambiente)") &&
              controlador.Contains("ViewBag.CheckoutAmbiente = null"),
              "Interface exige disponibilidade da API e inicia com emissao fechada");
        Check(view.Contains("@if (checkoutAtivo)") && view.Contains("data-ambiente=\"@checkoutAmbiente\"") &&
              view.Contains("id=\"checkout-submit\""), "Checkout publico so aparece com ambiente validado");
        Check(jsPublico.Contains("sessionStorage") && jsPublico.Contains("crypto.getRandomValues") &&
              !jsPublico.Contains("localStorage"), "Token forte restrito a sessao do navegador");
        Check(view.Contains("id=\"parcelamento-previa\"") &&
              jsPublico.Contains("CotarParcelamento?planoId") &&
              jsPublico.Contains("emissaoParceladaLiberada") &&
              jsPublico.Contains("valorTotalAceito") &&
              jsPublico.Contains("versaoPoliticaAceita") &&
              jsPublico.Contains("valorJuros") &&
              jsPublico.Contains("valorTarifas") &&
              jsPublico.Contains("aceiteParcela?.checked") &&
              view.Contains("id=\"parcelamento-aceite\"") &&
              !jsPublico.Contains("installmentCount"),
              "Checkout parcelado exige cotacao, aceite e autorizacao Sandbox sem dados de cartao");
        Check(jsPublico.Contains("RequestVerificationToken") &&
              jsPublico.Contains("X-Checkout-Token")&&jsPublico.Contains("X-Checkout-Environment"), "Checkout usa antiforgery e token de recuperacao");
        var helper=File.ReadAllText(Path.Combine(root,"wwwroot","js","checkout-asaas-link.js"));
        Check(helper.Contains("sandbox.asaas.com")&&helper.Contains("https://www.asaas.com/i/")&&helper.Contains("esperado !== recebido")&&
              jsPublico.Contains("PvhAsaasCheckoutLink.seguro") && !jsPublico.Contains("numeroCartao"),
              "Link validado e dados de cartao fora do frontend");
        Check(!js.Contains("A emissão da cobrança Asaas está em homologação.") &&
              js.Contains("checkoutSandboxDisponivel") &&
              js.Contains("A seleção não gera cobrança"),
              "Mensagem de pagamento informa disponibilidade real do checkout Sandbox");
        Check(view.Contains("A cobrança é gerada somente após a revisão e confirmação") &&
              view.Contains("a confirmacao cria uma cobranca real") && view.Contains("Nenhum pagamento real sera realizado"),
              "Fluxo explicita que escolher meio nao emite cobranca");
        Check(jsPublico.Contains("pix.hidden = false;") &&
              jsPublico.Contains("typeof result.pixCopiaCola === 'string'") &&
              jsPublico.Contains("typeof result.pixQrCodeBase64 === 'string'"),
              "PIX Copia e Cola pode aparecer sem exigir imagem QR valida");
        Check(jsPublico.Contains("function limparInstrucaoAnterior()") &&
              jsPublico.Contains("input.addEventListener('change'") &&
              jsPublico.Contains("limparInstrucaoAnterior();"),
              "Troca de meio remove instrucoes anteriores para evitar QR e boleto indevidos");
    }
}
