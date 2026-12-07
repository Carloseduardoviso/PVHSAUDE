using System.Net;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

/// <summary>
/// Teste EXPLICITO e isolado do Asaas Sandbox: registra uma UNICA adesao Pix
/// no banco LocalDB fixo de homologacao, para persistir referencias entre reinicios.
/// Nunca inicializa API, nao usa connection string de configuracao e nao confirma pagamento.
/// </summary>
internal static class AsaasSandboxPixLiveTests
{
    // Conta Sandbox nova: nunca reutilizar a base, cliente e referencia externa da conta anterior.
    private const string BancoTeste = "PVHSAUDE_AsaasSandbox_PixHomologacao_Conta02";
    private const decimal ValorTeste = 5.00m;
    private const string Marcador = "PVHSAUDE_ASAAS_PIX_SMOKE_V1";
    private const string CpfFicticio = "52998224725";

    public static async Task Run()
    {
        var segredos = new ConfigurationBuilder()
            .AddUserSecrets("PVHSAUDE.Api-8f425b31-2df4-4cc9-b41e-94a90b95f418")
            .AddEnvironmentVariables()
            .Build();
        var chave = segredos["Asaas:ApiKey"];
        if (string.IsNullOrWhiteSpace(chave) || !chave.StartsWith("$aact_hmlg_", StringComparison.Ordinal))
            throw new InvalidOperationException("Chave Asaas Sandbox valida nao localizada. Nenhuma escrita executada.");

        // Sobrescreve as flags APENAS neste processo: nunca habilita as escritas na API ou no Web.
        IConfiguration cfg = new ConfigurationBuilder().AddConfiguration(segredos)
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Asaas:Enabled"] = "true",
                ["Asaas:Environment"] = "Sandbox",
                ["Asaas:SandboxWritesEnabled"] = "true",
                ["Asaas:SandboxCheckoutEnabled"] = "true",
                ["Asaas:SandboxWorkerEnabled"] = "false",
                ["Asaas:SandboxFinancialPostingEnabled"] = "false",
                ["Asaas:SandboxPublicCheckoutEnabled"] = "false"
            }).Build();

        var conexao = "Server=(localdb)\\MSSQLLocalDB;Database=" + BancoTeste +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20";
        var opts = new DbContextOptionsBuilder<Context>().UseSqlServer(conexao).Options;

        // O lock de arquivo impede duas execucoes do runner simultaneamente.
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PVHSAUDE", "AsaasSandbox");
        Directory.CreateDirectory(dir);
        var trava = Path.Combine(dir, "pix-smoke.lock");
        using var lockFile = new FileStream(trava, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

        await using var db = new Context(opts, null!);
        if (!string.Equals(db.Database.GetDbConnection().Database, BancoTeste, StringComparison.Ordinal))
            throw new InvalidOperationException("Banco de homologacao nao corresponde ao permitido.");
        await db.Database.MigrateAsync(); // EXCLUSIVAMENTE sobre o LocalDB de homologacao.
        Console.WriteLine("PASS: migrations aplicadas apenas no LocalDB de homologacao.");

        var existentes = await db.IntencoesVenda.AsNoTracking()
            .Where(x => x.Endereco == Marcador)
            .OrderBy(x => x.CriadoEm).ToListAsync();
        if (existentes.Count > 1)
            throw new InvalidOperationException("Mais de um pedido de homologacao identificado; revisao manual exigida.");

        var pedido = existentes.SingleOrDefault();
        if (pedido is null)
        {
            var plano = new Plano("Plano homol Asaas Pix", "Somente homologacao sem carteira",
                ValorTeste, Periodicidade.Mensal, null);
            pedido = new IntencaoVenda("PVHSAUDE Cliente Teste", "teste@example.invalid",
                "", CpfFicticio, plano.Id, plano.Nome, plano.Valor, 0, Marcador, "[]",
                new DateTime(1995, 1, 15));
            db.Planos.Add(plano);
            db.IntencoesVenda.Add(pedido);
            await db.SaveChangesAsync();
            Console.WriteLine("PASS: pedido de homologacao persistido antes de qualquer chamada de escrita.");
        }
        if (pedido.ValorTotal != ValorTeste || pedido.QuantidadeDependentes != 0 ||
            pedido.Cpf != CpfFicticio || pedido.Nome != "PVHSAUDE Cliente Teste")
            throw new InvalidOperationException("Dados do pedido de homologacao divergentes.");

        var criada = await db.AsaasCobrancas.AsNoTracking()
            .SingleOrDefaultAsync(x => x.IntencaoVendaId == pedido.Id);
        if (criada is not null && (criada.Valor != ValorTeste || criada.Meio != "PIX"))
            throw new InvalidOperationException("Reserva existente diverge do teste Pix.");

        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromSeconds(30) };
        var client = new AsaasSandboxOperacoesClient(http, cfg);
        var disponivel = await client.VerificarConexaoSomenteLeituraAsync(default);
        if (!disponivel)
            throw new InvalidOperationException("GET autenticado de homologacao nao foi aprovado.");
        Console.WriteLine("PASS: Asaas Sandbox autenticado por GET.");

        var store = new AsaasCobrancaReservaStore(db);
        var orquestrador = new AsaasCobrancaOrquestrador(store, client, cfg);
        var checkout = new AsaasAdesaoCheckoutService(db, client, store, orquestrador, cfg);

        var vencimento = criada?.Vencimento ?? DateTime.UtcNow.Date.AddDays(5);
        AsaasCobrancaResumo? resultado;
        try
        {
            resultado = await checkout.PrepararCobrancaAsync(pedido.Id, "PIX", vencimento, default);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.BadRequest)
        {
            Console.WriteLine("BLOQUEADO: Asaas Sandbox rejeitou a cobranca (HTTP 400). Verificar cadastro e habilitacao de Pix.");
            Console.WriteLine("Reserva local preservada: esta solicitacao nao repetira POST automaticamente.");
            return;
        }
        catch (HttpRequestException)
        {
            Console.WriteLine("PENDENTE: erro de rede ou API. Reservas preservadas; nova execucao somente reconcilia.");
            throw;
        }
        if (resultado is null)
        {
            Console.WriteLine("PENDENTE: criacao externa incerta. Nenhum POST sera repetido neste pedido.");
            return;
        }

        var vinculada = await db.AsaasCobrancas.AsNoTracking()
            .SingleAsync(x => x.IntencaoVendaId == pedido.Id);
        if (vinculada.CobrancaAsaasId != resultado.Id ||
            vinculada.Valor != ValorTeste || vinculada.Meio != "PIX")
            throw new InvalidOperationException("Cobranca Sandbox nao foi vinculada corretamente.");

        var remoto = await client.BuscarCobrancaAsync(vinculada.ReferenciaExterna, default);
        var vinculoCliente = await db.AsaasClientes.AsNoTracking()
            .SingleAsync(x => x.IntencaoVendaId == pedido.Id);
        if (remoto is null || remoto.Id != vinculada.CobrancaAsaasId ||
            remoto.Valor != ValorTeste || remoto.ClienteId != vinculoCliente.ClienteAsaasId)
            throw new InvalidOperationException("Valor/cliente/referencia da cobranca externa divergente.");

        Console.WriteLine("PASS: cobranca Pix encontrada e validada no Asaas Sandbox.");
        Console.WriteLine("Identificador da cobranca de teste: " + remoto.Id);
        Console.WriteLine("Status Asaas: " + remoto.Status);
        Console.WriteLine("Valor de homologacao: R$ 5,00");
        if (Uri.TryCreate(remoto.UrlFatura, UriKind.Absolute, out var link) &&
            link.Scheme == Uri.UriSchemeHttps &&
            (link.Host == "sandbox.asaas.com" || link.Host.EndsWith(".sandbox.asaas.com", StringComparison.Ordinal)) &&
            string.IsNullOrEmpty(link.UserInfo))
            Console.WriteLine("Fatura de homologacao: " + link.AbsoluteUri);
        else
            Console.WriteLine("Fatura indisponivel ou host nao permitido. Consultar no painel Asaas Sandbox.");
        Console.WriteLine("NAO CONFIRMADO: nenhuma baixa financeira ou carteira foi ativada.");
    }
}
