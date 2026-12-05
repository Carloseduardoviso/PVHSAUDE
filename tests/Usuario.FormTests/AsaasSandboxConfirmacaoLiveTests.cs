using System.Net;
using System.Text.Json;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Enuns;

/// <summary>Confirma exclusivamente a cobranca Pix existente da segunda conta Sandbox.</summary>
internal static class AsaasSandboxConfirmacaoLiveTests
{
    private const string Banco = "PVHSAUDE_AsaasSandbox_PixHomologacao_Conta02";
    private const string IdEsperado = "pay_0_6i83fq14h3fg6i";
    public static async Task Run()
    {
        var secrets = new ConfigurationBuilder()
            .AddUserSecrets("PVHSAUDE.Api-8f425b31-2df4-4cc9-b41e-94a90b95f418")
            .AddEnvironmentVariables().Build();
        var chave = secrets["Asaas:ApiKey"];
        if (string.IsNullOrWhiteSpace(chave) ||
            !chave.StartsWith("$aact_hmlg_", StringComparison.Ordinal))
            throw new InvalidOperationException("Somente credencial Sandbox instalada localmente.");
        var config = new ConfigurationBuilder().AddConfiguration(secrets)
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Asaas:Enabled"] = "true", ["Asaas:Environment"] = "Sandbox",
                ["Asaas:SandboxWritesEnabled"] = "false",
                ["Asaas:SandboxWebhooksEnabled"] = "true",
                ["Asaas:SandboxFinancialPostingEnabled"] = "true",
                ["Asaas:SandboxWorkerEnabled"] = "false"
            }).Build();
        var connection = "Server=(localdb)\\MSSQLLocalDB;Database=" + Banco +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20";
        var options = new DbContextOptionsBuilder<Context>().UseSqlServer(connection).Options;

        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PVHSAUDE", "AsaasSandbox");
        Directory.CreateDirectory(folder);
        using var lockFile = new FileStream(Path.Combine(folder, "pix-smoke.lock"),
            FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        await using var db = new Context(options, null!);
        if (db.Database.GetDbConnection().Database != Banco ||
            !await db.Database.CanConnectAsync())
            throw new InvalidOperationException("Banco isolado da segunda conta nao disponivel.");
        // Sem migration nesta etapa: somente os registros persistidos da cobranca anterior.
        var reserva = await db.AsaasCobrancas.AsNoTracking()
            .SingleOrDefaultAsync(x => x.CobrancaAsaasId == IdEsperado);
        if (reserva is null || reserva.Valor != 5m || reserva.Meio != "PIX" ||
            reserva.Estado != "Criada" || reserva.IntencaoVendaId is null)
            throw new InvalidOperationException("Reserva original da cobranca Pix nao foi validada.");
        var adesao = await db.IntencoesVenda.AsNoTracking()
            .SingleAsync(x => x.Id == reserva.IntencaoVendaId);
        if (adesao.Endereco != "PVHSAUDE_ASAAS_PIX_SMOKE_V1" ||
            adesao.Status != StatusIntencaoVenda.AguardandoPagamento)
            throw new InvalidOperationException("Cobranca nao pertence a adesao de homologacao pendente.");
        var cliente = await db.AsaasClientes.AsNoTracking()
            .SingleAsync(x => x.IntencaoVendaId == adesao.Id);
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromSeconds(30) };
        var api = new AsaasSandboxOperacoesClient(http, config);
        var remoto = await api.BuscarCobrancaAsync(reserva.ReferenciaExterna, default);
        if (remoto is null || remoto.Id != IdEsperado || remoto.Valor != 5m ||
            remoto.ClienteId != cliente.ClienteAsaasId)
            throw new InvalidOperationException("Cobranca remota divergente. Nenhum POST enviado.");
        Console.WriteLine("PASS: referencia, pagador, valor e ambiente Sandbox conferidos.");
        if (remoto.Status == "PENDING")
        {
            using var request = new HttpRequestMessage(HttpMethod.Post,
                "https://api-sandbox.asaas.com/v3/sandbox/payment/" + IdEsperado + "/confirm");
            request.Headers.TryAddWithoutValidation("access_token", chave);
            request.Headers.UserAgent.ParseAdd("PVHSAUDE/1.0");
            using var response = await http.SendAsync(request, default);
            if (!response.IsSuccessStatusCode)
            {
                Console.WriteLine("PENDENTE: simulacao de pagamento retornou HTTP " +
                    (int)response.StatusCode + "; consultar GET antes de qualquer nova tentativa.");
                return;
            }
            Console.WriteLine("PASS: endpoint exclusivo Sandbox confirmou a simulacao de pagamento.");
        }
        else if (remoto.Status is "RECEIVED" or "CONFIRMED")
        {
            Console.WriteLine("PASS: cobranca ja confirmada anteriormente; sem novo POST.");
        }
        else
        {
            Console.WriteLine("BLOQUEADO: situacao da cobranca nao permite confirmar: " + remoto.Status);
            return;
        }
        remoto = await api.BuscarCobrancaAsync(reserva.ReferenciaExterna, default);
        if (remoto is null || remoto.Id != IdEsperado || remoto.Valor != 5m ||
            remoto.ClienteId != cliente.ClienteAsaasId ||
            remoto.Status is not ("RECEIVED" or "CONFIRMED"))
            throw new InvalidOperationException("Status de pagamento nao comprovado por GET autenticado.");
        Console.WriteLine("PASS: Asaas Sandbox confirma status " + remoto.Status + " por GET.");

        // Simulacao local do recebimento do evento: o endpoint de Webhook publico
        // nao foi exposto; o evento so e aceito se reconciliado por API autenticada.
        var tipo = remoto.Status == "RECEIVED" ? "PAYMENT_RECEIVED" : "PAYMENT_CONFIRMED";
        const string eventoId = "evt_pvh_sandbox_confirmacao_conta02_v1";
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(new
        {
            id = eventoId, @event = tipo, payment = new { id = IdEsperado }
        }));
        var inbox = new AsaasWebhookInbox(db, config);
        var novo = await inbox.ReceberAsync(json.RootElement, default);
        Console.WriteLine(novo ? "PASS: evento sintetico registrado na inbox isolada."
            : "PASS: reentrega deduplicada na inbox isolada.");
        var reconciliador = new AsaasWebhookConciliador(db, api, config);
        var conciliado = await reconciliador.ConciliarAsync(eventoId, default);
        var evento = await db.AsaasEventos.AsNoTracking().SingleAsync(x => x.EventoId == eventoId);
        if (!conciliado && evento.ProcessadoEmUtc is null)
            throw new InvalidOperationException("Evento nao foi conciliado na API autenticada.");
        Console.WriteLine("PASS: evento conciliado com a cobranca real do Sandbox.");
        var financeiro = new AsaasBaixaFinanceiraService(db, api, config);
        var baixou = await financeiro.AplicarAsync(eventoId, default);
        var baixas = await db.AsaasBaixas.AsNoTracking()
            .Where(x => x.CobrancaAsaasId == IdEsperado).ToListAsync();
        if (baixas.Count != 1 || baixas[0].Valor != 5m ||
            (await db.IntencoesVenda.AsNoTracking().SingleAsync(x => x.Id == adesao.Id)).Status !=
            StatusIntencaoVenda.PagamentoEfetuado)
            throw new InvalidOperationException("Baixa local nao refletiu confirmacao autenticada.");
        Console.WriteLine(baixou ? "PASS: baixa financeira unica em LocalDB de homologacao."
            : "PASS: baixa ja existente, sem duplicacao.");
        if (await financeiro.AplicarAsync(eventoId, default) ||
            await db.AsaasBaixas.AsNoTracking().CountAsync(x => x.CobrancaAsaasId == IdEsperado) != 1)
            throw new InvalidOperationException("Repeticao provocou baixa duplicada.");
        Console.WriteLine("PASS: reprocessamento idempotente, uma unica baixa de R$ 5,00.");
        Console.WriteLine("PASS: sem API principal, sem provisionar beneficiario/carteirinha.");
    }
}
