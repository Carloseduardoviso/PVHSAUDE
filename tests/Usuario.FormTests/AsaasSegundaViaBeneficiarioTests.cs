using System.Net;
using System.Text;
using System.Text.Json;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class AsaasSegundaViaBeneficiarioTests
{
    private static void Check(bool ok, string title)
    {
        if (!ok) throw new Exception("FAIL: " + title);
        Console.WriteLine("PASS: " + title);
    }
    public static async Task Run()
    {
        var database = "PVHSAUDE_SegVia_" + Guid.NewGuid().ToString("N")[..9];
        var options = new DbContextOptionsBuilder<Context>().UseSqlServer(
            "Server=(localdb)\\MSSQLLocalDB;Database=" + database +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
        await using var db = new Context(options, null!);
        try
        {
            await db.Database.MigrateAsync();
            Check(db.Database.GetDbConnection().Database == database, "Segunda via somente em LocalDB isolado");
            var hoje = DateTime.UtcNow.AddHours(-4).Date;
            var plano = new Plano("Plano segunda via", null, 100m, Periodicidade.Mensal, null);
            var titular = new Beneficiario("Titular", "52998224725", new DateTime(1980,1,1), plano.Id, hoje, hoje.AddYears(1));
            var outro = new Beneficiario("Outro", "11122233344", new DateTime(1982,1,1), plano.Id, hoje, hoje.AddYears(1));
            var dependente = new Dependente(titular.Id, "Dependente", "12345678909", new DateTime(2001,2,3), GrauParentesco.Filho);
            var conta = new Usuario { Role = Role.Beneficiario, Ativo = true, BeneficiarioId = titular.Id, CpfSolicitado = titular.Cpf };
            var contaDependente = new Usuario { Role = Role.Beneficiario, Ativo = true, BeneficiarioId = titular.Id, CpfSolicitado = dependente.Cpf };
            var contaOutro = new Usuario { Role = Role.Beneficiario, Ativo = true, BeneficiarioId = outro.Id, CpfSolicitado = outro.Cpf };
            foreach (var u in new[] { conta, contaDependente, contaOutro })
            {
                u.Email = $"teste-{u.Id:N}@example.invalid"; u.EmailNormalizado = u.Email.ToUpperInvariant();
            }
            var contrato = new Contrato("FAMILIA-A", titular.Id, plano.Id, 100m, Periodicidade.Mensal, hoje, hoje.AddDays(5));
            var parcela = new Mensalidade(contrato, 1);
            var cliente = new AsaasClienteVinculo(titular.Id, null);
            cliente.VincularCliente("cus_familia_a");
            var vinculo = new AsaasCobrancaVinculo(Guid.NewGuid(), parcela.Id, null, 100m, parcela.DataVencimento, "PIX");
            vinculo.VincularCobranca("pay_familia_a");
            db.AddRange(plano, titular, outro, dependente, conta, contaDependente, contaOutro,
                contrato, parcela, cliente, vinculo);
            await db.SaveChangesAsync();
            var fake = new FakeAsaas(vinculo.ReferenciaExterna);
            using var http = new HttpClient(fake);
            IConfiguration Config(bool on) => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>
            {
                ["Asaas:Enabled"] = "true", ["Asaas:Environment"] = "Sandbox",
                ["Asaas:SandboxSegundaViaBeneficiarioEnabled"] = on.ToString(),
                ["Asaas:ApiKey"] = "chave-ficticia"
            }).Build();
            AsaasSegundaViaBeneficiarioService Service(bool on) => new(db,
                new AsaasSandboxOperacoesClient(http, Config(on)), Config(on));
            Check(await Service(false).ConsultarAsync(conta.Id, parcela.Id, default) is null && fake.Calls == 0,
                "Funcionalidade bloqueada por padrao sem HTTP");
            Check(await Service(true).ConsultarAsync(contaOutro.Id, parcela.Id, default) is null && fake.Calls == 0,
                "Outro titular nao consulta fatura nem faz HTTP");
            Check(await Service(true).ConsultarAsync(Guid.Empty, parcela.Id, default) is null && fake.Calls == 0,
                "Identificador de acesso invalido e bloqueado");
            var service = Service(true);
            var resposta = await service.ConsultarAsync(conta.Id, parcela.Id, default);
            Check(resposta?.UrlPagamento == "https://sandbox.asaas.com/i/teste" &&
                resposta.PixCopiaCola == "00020126300014br.gov.bcb.pix0108TESTE1235204000053039865802BR5908TESTEPIX6011PORTO VELHO62070503ABC63041869" && resposta.Meio == "PIX",
                "Titular recebe segunda via e PIX validos");
            var dependenteResposta = await service.ConsultarAsync(contaDependente.Id, parcela.Id, default);
            Check(dependenteResposta?.UrlPagamento == resposta?.UrlPagamento,
                "Dependente vinculado recebe mesma fatura familiar");
            Check(fake.Posts == 0, "Segunda via nunca cria cobranca Asaas por POST");
            fake.Status = "RECEIVED";
            Check(await service.ConsultarAsync(conta.Id, parcela.Id, default) is null,
                "Cobranca ja recebida nao disponibiliza instrucao");
            fake.Status = "PENDING";
            fake.Customer = "cus_outra_pessoa";
            Check(await service.ConsultarAsync(conta.Id, parcela.Id, default) is null,
                "Cliente Asaas divergente fica bloqueado");
            fake.Customer = "cus_familia_a";
            fake.BillingType = "CREDIT_CARD";
            Check(await service.ConsultarAsync(conta.Id, parcela.Id, default) is null,
                "Segunda via rejeita modalidade diferente da reserva PIX");
            fake.BillingType = "PIX";
            fake.Value = 101m;
            Check(await service.ConsultarAsync(conta.Id, parcela.Id, default) is null,
                "Valor de cobranca divergente fica bloqueado");
            fake.Value = 100m;
            fake.Url = "https://evil.example/boleto";
            Check(await service.ConsultarAsync(conta.Id, parcela.Id, default) is null,
                "Dominio externo nao e apresentado");
            fake.Url = "https://sandbox.asaas.com/i/teste";
            var baixa = new AsaasBaixaFinanceira(vinculo, "evt_pago");
            db.AsaasBaixas.Add(baixa);
            await db.SaveChangesAsync();
            var antes = fake.Calls;
            Check(await service.ConsultarAsync(conta.Id, parcela.Id, default) is null && fake.Calls == antes,
                "Baixa ativa bloqueia segunda via antes da rede");
            Check(await db.Pagamentos.CountAsync() == 0 && await db.AsaasCobrancas.CountAsync() == 1,
                "Nenhuma consulta cria pagamento ou cobranca duplicada");
            Check(AsaasSegundaViaBeneficiarioService.UrlSandboxSegura("https://sandbox.asaas.com/i/cobranca") is not null &&
                AsaasSegundaViaBeneficiarioService.UrlSandboxSegura("https://sandbox.asaas.com.evil.example/i") is null,
                "Link aceito exclusivamente do dominio Asaas Sandbox");
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
    private sealed class FakeAsaas(string reference) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public int Posts { get; private set; }
        public string Status { get; set; } = "PENDING";
        public string BillingType { get; set; } = "PIX";
        public string Customer { get; set; } = "cus_familia_a";
        public decimal Value { get; set; } = 100m;
        public string Url { get; set; } = "https://sandbox.asaas.com/i/teste";
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            if (request.Method != HttpMethod.Get) Posts++;
            var path = request.RequestUri!.AbsolutePath;
            string json = path.EndsWith("/pixQrCode")
                ? JsonSerializer.Serialize(new { payload = "00020126300014br.gov.bcb.pix0108TESTE1235204000053039865802BR5908TESTEPIX6011PORTO VELHO62070503ABC63041869", encodedImage = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVQIHWP4z8DwHwAFgAI/ScL/nwAAAABJRU5ErkJggg==" })
                : path.EndsWith("/payments")
                    ? JsonSerializer.Serialize(new { data = new[] { new { id = "pay_familia_a", externalReference = reference,
                        status = Status, value = Value, customer = Customer, billingType = BillingType,
                        invoiceUrl = Url } }, hasMore = false })
                    : throw new Exception("HTTP inesperado: " + path);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new StringContent(json, Encoding.UTF8, "application/json") });
        }
    }
}
