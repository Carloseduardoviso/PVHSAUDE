using System.Net;
using System.Net.Http.Json;
using System.Text;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class AsaasReservaSqlTests
{
    public static async Task Run()
    {
        static void Check(bool ok, string nome)
        {
            if (!ok) throw new Exception("FAIL: " + nome);
            Console.WriteLine("PASS: " + nome);
        }
        static async Task Rejeitar(Func<Task> acao, string nome)
        {
            try { await acao(); throw new Exception("FAIL: " + nome); }
            catch (InvalidOperationException) { Console.WriteLine("PASS: " + nome); }
        }

        var nomeBanco = "PVHSAUDE_AsaasTeste_" + Guid.NewGuid().ToString("N")[..10];
        var cs = "Server=(localdb)\\MSSQLLocalDB;Database=" + nomeBanco +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20";
        var opcoes = new DbContextOptionsBuilder<Context>().UseSqlServer(cs).Options;
        await using var db = new Context(opcoes, null!);
        try
        {
            await db.Database.MigrateAsync();
            Check(db.Database.GetDbConnection().Database == nomeBanco, "SQL usa somente banco temporario");
            // Gate de identidade validado no proprio LocalDB descartavel.
            var identidadeBanco = Guid.NewGuid();
            var identidadeConta = Guid.NewGuid();
            IConfiguration ConfiguracaoBanco(Guid banco, Guid conta) => new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Asaas:Enabled"] = "true",
                    ["Asaas:Environment"] = "Sandbox",
                    ["Asaas:DatabaseIdentity"] = banco.ToString(),
                    ["Asaas:Sandbox:AccountIdentity"] = conta.ToString(),
                    ["ConnectionStrings:DefaultConnection"] = cs
                }).Build();
            await Rejeitar(() => AsaasDatabaseGuard.VerificarAsync(
                ConfiguracaoBanco(identidadeBanco, identidadeConta)),
                "Banco temporario sem identidade Asaas nao inicia integracao");
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO dbo.AsaasAmbienteBanco (Id, AmbienteAsaas, DatabaseIdentity, ContaAsaasIdentidade) VALUES ({1}, {"Sandbox"}, {identidadeBanco}, {identidadeConta})");
            await AsaasDatabaseGuard.VerificarAsync(ConfiguracaoBanco(identidadeBanco, identidadeConta));
            Check(true, "Banco temporario com identidade correta autorizado");
            await db.Database.ExecuteSqlRawAsync(
                "ALTER TABLE dbo.AsaasAmbienteBanco NOCHECK CONSTRAINT CK_AsaasAmbienteBanco_Id");
            await db.Database.ExecuteSqlRawAsync(
                "INSERT INTO dbo.AsaasAmbienteBanco (Id, AmbienteAsaas, DatabaseIdentity, ContaAsaasIdentidade) " +
                "SELECT 2, AmbienteAsaas, DatabaseIdentity, ContaAsaasIdentidade FROM dbo.AsaasAmbienteBanco WHERE Id = 1");
            await Rejeitar(() => AsaasDatabaseGuard.VerificarAsync(
                ConfiguracaoBanco(identidadeBanco, identidadeConta)),
                "SQL recusa banco com segundo marcador mesmo que o principal seja correto");
            await db.Database.ExecuteSqlRawAsync("DELETE FROM dbo.AsaasAmbienteBanco WHERE Id = 2");
            await db.Database.ExecuteSqlRawAsync(
                "ALTER TABLE dbo.AsaasAmbienteBanco WITH CHECK CHECK CONSTRAINT CK_AsaasAmbienteBanco_Id");
            await AsaasDatabaseGuard.VerificarAsync(ConfiguracaoBanco(identidadeBanco, identidadeConta));
            Check(true, "SQL aceita marcador unico apos restaurar constraint");
            await Rejeitar(() => AsaasDatabaseGuard.VerificarAsync(
                ConfiguracaoBanco(Guid.NewGuid(), identidadeConta)),
                "Identidade divergente do banco SQL rejeitada");
            await Rejeitar(() => AsaasDatabaseGuard.VerificarAsync(
                ConfiguracaoBanco(identidadeBanco, Guid.NewGuid())),
                "Identidade divergente da conta Asaas rejeitada");
            var hoje = new DateTime(2026, 12, 5);
            var plano = new Plano("Teste Asaas", null, 89.90m, Periodicidade.Mensal, null);
            var beneficiario = new Beneficiario("Pagador teste", "00000000000",
                new DateTime(1990, 1, 1), plano.Id, hoje, hoje.AddYears(1));
            var contrato = new Contrato("ASAAS-TESTE-" + Guid.NewGuid().ToString("N")[..8],
                beneficiario.Id, plano.Id, 89.90m, Periodicidade.Mensal, hoje, hoje.AddMonths(1));
            var mensalidade = new Mensalidade(contrato, 1);
            var clienteVinculado = new AsaasClienteVinculo(beneficiario.Id,null);
            clienteVinculado.VincularCliente("cus_teste");
            db.AddRange(plano, beneficiario, contrato, mensalidade, clienteVinculado);
            await db.SaveChangesAsync();

            var id = Guid.NewGuid();
            var a = new AsaasCobrancaReservaStore(new Context(opcoes, null!));
            var b = new AsaasCobrancaReservaStore(new Context(opcoes, null!));
            var dupla = await Task.WhenAll(
                a.ReservarAsync(id, mensalidade.Id, null, mensalidade.Valor, mensalidade.DataVencimento, "PIX", default),
                b.ReservarAsync(id, mensalidade.Id, null, mensalidade.Valor, mensalidade.DataVencimento, "PIX", default));
            Check(dupla[0].Id == dupla[1].Id, "Duas reservas simultaneas resultam na mesma cobranca");
            Check(await db.AsaasCobrancas.CountAsync() == 1, "SQL persiste somente uma reserva");
            await using (var outroContexto = new Context(opcoes, null!))
            {
                await Rejeitar(async () => _ = await new AsaasCobrancaReservaStore(outroContexto)
                    .ReservarAsync(Guid.NewGuid(), mensalidade.Id, null, mensalidade.Valor,
                        mensalidade.DataVencimento, "PIX", default),
                    "Origem nao aceita outra solicitacao");
            }

            await using var claima = new Context(opcoes, null!);
            await using var claimb = new Context(opcoes, null!);
            var claims = await Task.WhenAll(
                new AsaasCobrancaReservaStore(claima).PrepararAsync(id, default),
                new AsaasCobrancaReservaStore(claimb).PrepararAsync(id, default));
            Check(claims.Count(x => x.PrimeiroEnvio) == 1, "Somente um worker recebe permissao para primeiro envio");
            Check((await db.AsaasCobrancas.AsNoTracking().SingleAsync()).Estado == "ReconciliacaoPendente",
                "Marcacao de resultado incerto persiste antes do POST");

            await using (var vinculoCtx = new Context(opcoes, null!))
            {
                await new AsaasCobrancaReservaStore(vinculoCtx).VincularAsync(id, "pay_ensaio", default);
            }
            Check((await db.AsaasCobrancas.AsNoTracking().SingleAsync()).CobrancaAsaasId == "pay_ensaio",
                "Vinculo confirmado e persistido");
            await using (var duplicado = new Context(opcoes, null!))
            {
                await Rejeitar(() => new AsaasCobrancaReservaStore(duplicado)
                    .VincularAsync(id, "pay_diferente", default), "Vinculo externo nao pode ser trocado");
            }

            // Um novo ciclo testa o orquestrador com HTTP local simulado.
            var contrato2 = new Contrato("ASAAS-TESTE-" + Guid.NewGuid().ToString("N")[..8],
                beneficiario.Id, plano.Id, 89.90m, Periodicidade.Mensal, hoje, hoje.AddMonths(1));
            var parcela2 = new Mensalidade(contrato2, 1);
            db.AddRange(contrato2, parcela2);
            await db.SaveChangesAsync();
            await using (var invalidos = new Context(opcoes, null!))
            {
                var reservaInvalida = new AsaasCobrancaReservaStore(invalidos);
                await Rejeitar(() => reservaInvalida.ReservarAsync(Guid.NewGuid(), parcela2.Id, null,
                    1m, parcela2.DataVencimento, "PIX", default),
                    "SQL impede cobranca acima ou abaixo do saldo verdadeiro");
                await Rejeitar(() => reservaInvalida.ReservarAsync(Guid.NewGuid(), parcela2.Id, null,
                    89.90m, parcela2.DataVencimento.AddDays(1), "PIX", default),
                    "SQL impede data de vencimento divergente");
            }
            var id2 = Guid.NewGuid();
            await using var orquestradorContexto = new Context(opcoes, null!);
            var store2 = new AsaasCobrancaReservaStore(orquestradorContexto);
            var reservado = await store2.ReservarAsync(id2, parcela2.Id, null, 89.90m,
                parcela2.DataVencimento, "PIX", default);
            var fake = new Simulador();
            fake.Responder(AsaasSandboxEmissaoStrictTests.EmptyList);
            fake.Responder(AsaasSandboxEmissaoStrictTests.Payment("pay_sandbox",reservado.ReferenciaExterna,"PENDING",89.90m,"cus_teste","PIX"));
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Asaas:Enabled"] = "true", ["Asaas:Environment"] = "Sandbox",
                ["Asaas:SandboxWritesEnabled"] = "true", ["Asaas:ApiKey"] = AsaasSandboxFinanceiroStrictTests.Key,
                ["Asaas:DatabaseIdentity"] = identidadeBanco.ToString(),
                ["Asaas:Sandbox:AccountIdentity"] = identidadeConta.ToString(),
                ["Asaas:Sandbox:RemoteAccountId"] = AsaasSandboxFinanceiroStrictTests.RemoteAccount
            }).Build();
            using var http = new HttpClient(fake);
            var api = new AsaasSandboxOperacoesClient(http, config);
            var bloqueado = new AsaasCobrancaOrquestrador(store2, api,
                new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build());
            await Rejeitar(() => bloqueado.ProcessarAsync(id2, "cus_teste", default),
                "Integracao desabilitada nao inicia cobranca");
            Check((await db.AsaasCobrancas.AsNoTracking().SingleAsync(x => x.SolicitacaoId == id2)).Estado == "Pendente",
                "Opt-in invalido nao modifica reserva persistida");
            var processo = new AsaasCobrancaOrquestrador(store2, api, config);
            var primeira = await processo.ProcessarAsync(id2, "cus_teste", default);
            Check(primeira?.Id == "pay_sandbox" && fake.Metodos.SequenceEqual(["GET", "POST"]),
                "Orquestrador consulta antes de criar um unico pagamento");
            Check((await db.AsaasCobrancas.AsNoTracking().SingleAsync(x => x.SolicitacaoId == id2))
                .CobrancaAsaasId == "pay_sandbox", "Criacao externa confirma o vinculo SQL");
            var repetida = await processo.ProcessarAsync(id2, "cus_teste", default);
            Check(repetida?.Id == "pay_sandbox" && fake.Metodos.Count == 2,
                "Chamada repetida nao cria nova cobranca externa");
            Console.WriteLine("PASS: SQL temporario testou reservas, locks e processamento HTTP simulado");
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    private sealed class Simulador : HttpMessageHandler
    {
        private readonly Queue<string> _respostas = new();
        public List<string> Metodos { get; } = [];
        public void Responder(string json) => _respostas.Enqueue(json);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (AsaasSandboxFinanceiroStrictTests.IsAccount(request)) return Task.FromResult(AsaasSandboxFinanceiroStrictTests.AccountResponse());
            Metodos.Add(request.Method.Method);
            if (!_respostas.TryDequeue(out var resposta))
                throw new InvalidOperationException("HTTP Asaas inesperado.");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(resposta, Encoding.UTF8, "application/json")
            });
        }
    }
}
