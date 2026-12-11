using System.Diagnostics;

internal static class RegressionSuite
{
    private static readonly string[] LocalSuites =
    [
        "testar-webhook", "testar-configuracao", "testar-diagnosticos",
        "testar-auditoria-sql", "testar-identidade", "testar-pacote", "testar-producao", "testar-sql-producao", "testar-cliente-producao", "testar-catalogo-webhooks"
    ];

    private static readonly string[] ApplicationSuites =
    [
        "--asaas", "--asaas-sql", "--asaas-webhook", "--asaas-webhook-generico", "--asaas-fila", "--asaas-conciliacao",
        "--asaas-baixa", "--asaas-worker", "--asaas-inspecao", "--asaas-decisao-auditoria", "--asaas-webhook-admin", "--asaas-webhook-monitoramento", "--asaas-checkout-publico",
        "--asaas-disponibilidade", "--asaas-meios", "--asaas-checkout-sql",
        "--asaas-probe", "--asaas-admin-consulta", "--asaas-diagnostico",
        "--financeiro-beneficiario-sql", "--asaas-segunda-via",
        "--asaas-mensalidade-checkout", "--asaas-ambientes"
    ];

    private static async Task<bool> RunCommandAsync(string executable, string directory,
        string label, IEnumerable<string> commandArgs, int timeoutSeconds = 100)
    {
        var info = new ProcessStartInfo(executable)
        {
            WorkingDirectory = directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var arg in commandArgs) info.ArgumentList.Add(arg);
        // No external live test commands here. Avoid inheriting keys from the parent.
        foreach (var key in info.Environment.Keys.Cast<string>().Where(x =>
            x.StartsWith("Asaas__", StringComparison.OrdinalIgnoreCase) ||
            x.StartsWith("ConnectionStrings__", StringComparison.OrdinalIgnoreCase)).ToArray())
            info.Environment.Remove(key);
        // Nao injetar flags globais que sobrescrevam fixtures de configuracao
        // locais: os testes offline sao responsaveis por construir seus mocks.

        using var process = new Process { StartInfo = info };
        process.Start();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            Console.WriteLine("FAIL: " + label + ": limite de tempo atingido.");
            return false;
        }
        var output = await stdout;
        var errors = await stderr;
        var count = output.Split('\n').Count(x => x.TrimStart().StartsWith("PASS", StringComparison.Ordinal));
        if (process.ExitCode != 0 || count == 0)
        {
            Console.WriteLine("FAIL: " + label + " (exit=" + process.ExitCode + ")");
            // Avoid revealing outputs or error messages that might contain configuration.
            return false;
        }
        Console.WriteLine("PASS: " + label + " (" + count + " verificacoes)");
        return true;
    }

    internal static async Task<bool> RunAsync(string repository)
    {
        var root = Path.GetFullPath(repository);
        var toolsAssembly = Path.Combine(root,"src","Tools.Asaas","bin","Release","net10.0","PVHSAUDE.Tools.Asaas.dll");
        var formAssembly = Path.Combine(root,"tests","Usuario.FormTests","bin","Release","net10.0","Usuario.FormTests.dll");
        if (!File.Exists(toolsAssembly) || !File.Exists(formAssembly))
        {
            Console.WriteLine("BLOQUEADO: compilar projetos Release antes da regressao.");
            return false;
        }
        int passed = 0;
        foreach (var name in LocalSuites)
        {
            var args = new List<string> { toolsAssembly, name };
            if (name == "testar-pacote") args.Add(root);
            if (!await RunCommandAsync("dotnet",root,name,args)) return false;
            passed++;
        }
        foreach (var name in ApplicationSuites)
        {
            if (!await RunCommandAsync("dotnet",root,name,[formAssembly,name])) return false;
            passed++;
        }
        Console.WriteLine("PASS: regressao C# consolidada, " + passed + "/" +
            (LocalSuites.Length + ApplicationSuites.Length) + " suites offline.");
        return true;
    }
}
