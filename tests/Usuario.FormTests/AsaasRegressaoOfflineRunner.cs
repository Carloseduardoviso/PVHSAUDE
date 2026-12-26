using System.Text;

internal static class AsaasRegressaoOfflineRunner
{
    private static readonly (string Nome, Func<Task> Executar)[] Suites =
    [
        ("--asaas", async () => {await AsaasSandboxTests.Run(); AsaasPersistenciaTests.Run(); await AsaasOperacoesTests.Run();}),
        ("--asaas-ambientes", () => {AsaasEnvironmentPolicyTests.Run(); return Task.CompletedTask;}),
        ("--asaas-production-consulta", AsaasProductionConsultaClientTests.RunAsync),
        ("--asaas-emissao-avulsa-payload", () => {AsaasCobrancaAvulsaPayloadTests.Run(); return Task.CompletedTask;}),
        ("--asaas-production-reserva-guard", () => {AsaasProductionReservaSqlTests.RunGuard(); return Task.CompletedTask;}),
        ("--asaas-production-reserva-sql", AsaasProductionReservaSqlTests.Run),
        ("--asaas-sql", AsaasReservaSqlTests.Run),
        ("--asaas-webhook", AsaasWebhookTests.Run),
        ("--asaas-conciliacao", AsaasConciliacaoTests.Run),
        ("--asaas-baixa", AsaasBaixaTests.Run),
        ("--asaas-worker", AsaasWorkerTests.Run),
        ("--asaas-checkout", () => {AsaasCheckoutInterfaceTests.Run(); return Task.CompletedTask;}),
        ("--asaas-checkout-publico", AsaasCheckoutPublicoTests.Run),
        ("--asaas-disponibilidade", AsaasCheckoutDisponibilidadeTests.Run),
        ("--asaas-meios", AsaasCheckoutMeiosTests.Run),
        ("--asaas-checkout-sql", AsaasCheckoutSqlTests.Run),
        ("--asaas-parcelamento", () => {AsaasParcelamentoPolicyTests.Run(); AsaasParcelamentoEmissaoTests.Run(); return Task.CompletedTask;}),
        ("--asaas-parcelamento-sql", AsaasParcelamentoPersistenciaTests.Run),
        ("--asaas-parcelamento-emissao-sql", AsaasParcelamentoEmissaoSqlTests.Run),
        ("--asaas-parcelas-ledger-sql", AsaasParcelasControleSqlTests.Run),
        ("--asaas-parcelas-conciliacao-sql", AsaasParcelasConciliacaoSqlTests.Run),
        ("--asaas-webhook-parcelas-ponte-sql", AsaasWebhookParcelasPonteSqlTests.Run),
        ("--asaas-webhook-parcelas-decisao-sql", AsaasWebhookParcelasDecisaoSqlTests.Run),
        ("--asaas-parcelas-admin-sql", AsaasParcelasAdminTests.Run),
        ("--asaas-parcelas-painel-web", AsaasParcelasPainelWebTests.Run),
        ("--asaas-parcelas-painel-sql", AsaasParcelasPainelSqlTests.Run),
        ("--asaas-checkout-parcelado-publico-sql", AsaasCheckoutParceladoPublicoSqlTests.Run),
        ("--asaas-parcelas-elegibilidade-sql", AsaasParcelasElegibilidadeSqlTests.Run),
        ("--asaas-parcelas-risco-carteirinha-sql", AsaasParcelasRiscoCarteirinhaSqlTests.Run),
        ("--asaas-parcelas-reversoes-sql", AsaasParcelasReversoesSqlTests.Run),
        ("--asaas-parcelas-vencimentos-sql", AsaasParcelasVencimentosSqlTests.Run),
        ("--asaas-assinaturas-previa-sql", AsaasAssinaturaRecorrenciaPreviaSqlTests.Run),
        ("--asaas-assinaturas-reserva-sql", AsaasAssinaturaReservaSqlTests.Run),
        ("--asaas-probe", AsaasReadProbeTests.Run),
        ("--asaas-admin-consulta", AsaasConsultaAdministrativaTests.Run),
        ("--asaas-diagnostico", () => {AsaasDiagnosticoFinanceiroTests.Run(); return Task.CompletedTask;}),
        ("--financeiro-beneficiario-sql", FinanceiroBeneficiarioConsultaTests.Run),
        ("--asaas-segunda-via", AsaasSegundaViaBeneficiarioTests.Run),
        ("--asaas-mensalidade-checkout", AsaasMensalidadeCheckoutTests.Run)
    ];

    public static async Task Run()
    {
        int passed = 0, checkedCount = 0;
        foreach (var suite in Suites)
        {
            Console.WriteLine("Executando suite C#: " + suite.Nome);
            var original = Console.Out;
            using var buffer = new StringWriter(new StringBuilder());
            try
            {
                Console.SetOut(buffer);
                await suite.Executar();
            }
            finally { Console.SetOut(original); }
            var output = buffer.ToString();
            var checks = output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Count(line => line.TrimStart().StartsWith("PASS:", StringComparison.Ordinal));
            if (checks < 1)
            {
                Console.Error.WriteLine(output);
                throw new InvalidOperationException(
                    $"Suite {suite.Nome} nao confirmou PASS.");
            }
            checkedCount += checks;
            Console.WriteLine($"PASS: {suite.Nome} ({checks} verificacoes C#)");
            passed++;
        }
        Console.WriteLine(
            $"PASS: regressao Asaas offline C#. Suites={passed}; verificacoes={checkedCount}.");
        Console.WriteLine("Nenhum script PowerShell e invocado por este runner.");
    }
}
