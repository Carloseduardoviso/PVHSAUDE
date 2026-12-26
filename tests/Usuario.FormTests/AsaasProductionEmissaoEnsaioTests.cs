using System.Text;
using System.Text.Json;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class AsaasProductionEmissaoEnsaioTests
{
    internal sealed class FakeTransport(Func<AsaasCobrancaAvulsaPayload, byte[]> response)
        : IAsaasProductionEmissaoSimuladaTransport
    {
        private int calls;
        public int Calls => calls;
        public AsaasCobrancaAvulsaPayload? Payload { get; private set; }
        public Task<ReadOnlyMemory<byte>> EmitirFicticioAsync(AsaasCobrancaAvulsaPayload payload, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Interlocked.Increment(ref calls);
            Payload = payload;
            return Task.FromResult<ReadOnlyMemory<byte>>(response(payload));
        }
    }

    internal static IConfiguration Config(Guid db, Guid account, bool optIn = true, bool active = false,
        string? key = null)
    {
        var values = new Dictionary<string, string?>
        {
            ["Asaas:Environment"] = "Production", ["Asaas:Enabled"] = active.ToString(),
            ["Asaas:Production:EmissionSimulationEnabled"] = optIn.ToString(),
            ["Asaas:DatabaseIdentity"] = db.ToString(), ["Asaas:Production:AccountIdentity"] = account.ToString(),
            ["Asaas:Production:ApiKey"] = key
        };
        foreach (var flag in new[] { "SandboxWritesEnabled", "SandboxCheckoutEnabled",
            "SandboxPublicCheckoutEnabled", "SandboxMensalidadeCheckoutEnabled",
            "SandboxSegundaViaBeneficiarioEnabled", "SandboxWebhooksEnabled",
            "SandboxFinancialPostingEnabled", "SandboxWorkerEnabled", "SandboxReadProbeEnabled" })
            values["Asaas:" + flag] = "false";
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    internal static byte[] Response(AsaasCobrancaAvulsaPayload p, string id,
        string status = "PENDING", decimal? value = null, string? customer = null,
        string? reference = null, string? method = null, bool deleted = false, string? url = null) =>
        JsonSerializer.SerializeToUtf8Bytes(new { id, customer = customer ?? p.Customer,
            billingType = method ?? p.BillingType, value = value ?? p.Value,
            externalReference = reference ?? p.ExternalReference, deleted, status,
            invoiceUrl = url ?? "https://checkout.synthetic.invalid/invoice/" + id });

    public static async Task Run()
    {
        static void Check(bool ok, string label)
        {
            if (!ok) throw new Exception("FAIL: " + label);
            Console.WriteLine("PASS: " + label);
        }
        static async Task Reject(Func<Task> action, string label)
        {
            try { await action(); }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException or JsonException or TimeoutException)
            { Console.WriteLine("PASS: " + label); return; }
            throw new Exception("FAIL: " + label);
        }
        var database = "PVHSAUDE_AsaasProductionTeste_" + Guid.NewGuid().ToString("N");
        var cs = "Server=(localdb)\\MSSQLLocalDB;Database=" + database +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20";
        var options = new DbContextOptionsBuilder<Context>().UseSqlServer(cs).Options;
        var dbId = Guid.NewGuid();
        var account = Guid.NewGuid();
        var plano = new Plano("Plano ficticio", null, 89.90m, Periodicidade.Mensal, null);
        await using var fixture = new Context(options, null!);
        var vencimento = new DateTime(2027, 1, 15);
        async Task<T> Use<T>(Func<AsaasProductionReservaEnsaioStore, Task<T>> work, Guid? conta = null)
        {
            await using var ctx = new Context(options, null!);
            return await work(new AsaasProductionReservaEnsaioStore(ctx, dbId, conta ?? account));
        }
        async Task<Guid> Reserve(string meio)
        {
            var adesao = new IntencaoVenda("Sintetico", "sintetico@example.invalid", "", "00000000000",
                plano.Id, plano.Nome, 89.90m, 0, "", "");
            var cliente = AsaasClienteVinculo.CriarParaAmbiente("Production", null, adesao.Id);
            cliente.VincularCliente("cus_" + Guid.NewGuid().ToString("N"));
            fixture.AddRange(adesao, cliente);
            await fixture.SaveChangesAsync();
            var req = Guid.NewGuid();
            _ = await Use(x => x.ReservarAdesaoAsync(req, adesao.Id, 89.90m, vencimento, meio, default));
            return req;
        }
        Task<AsaasProductionEmissaoEnsaioTicket?> Claim(Guid req) =>
            Use(x => x.PrepararEmissaoSimuladaAsync(req, default));
        Task<AsaasCobrancaVinculo> Read(Guid req) => fixture.AsaasCobrancas.AsNoTracking()
            .SingleAsync(x => x.SolicitacaoId == req);
        Task<AsaasProductionReferenceOutcome> Link(Guid req, AsaasProductionEmissaoObservation observation) =>
            Use(x => x.VincularEmissaoSimuladaAsync(req, observation, default));
        AsaasProductionEmissaoEnsaioClient Client(FakeTransport transport, IConfiguration? config = null) =>
            new(config ?? Config(dbId, account), transport);
        try
        {
            await fixture.Database.MigrateAsync();
            await fixture.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO dbo.AsaasAmbienteBanco (Id, AmbienteAsaas, DatabaseIdentity, ContaAsaasIdentidade) VALUES (1, {"Production"}, {dbId}, {account})");
            fixture.Add(plano);
            await fixture.SaveChangesAsync();

            Check(typeof(AsaasProductionEmissaoEnsaioTicket).GetConstructors().Length == 0 &&
                typeof(AsaasProductionEmissaoObservation).GetConstructors().Length == 0 &&
                typeof(AsaasProductionEmissaoObservation).GetProperties().All(x => !x.CanWrite),
                "Ticket e recibo sem construcao publica");
            var request = await Reserve("PIX");
            await Reject(() => Use(x => x.PrepararEmissaoSimuladaAsync(request, default), Guid.NewGuid()),
                "Marcador de conta divergente bloqueia ticket");
            Check((await Read(request)).Estado == "Pendente", "Marcador divergente preserva reserva pendente");

            string? firstPayment = null;
            foreach (var meio in new[] { "PIX", "BOLETO", "CREDIT_CARD" })
            {
                var req = meio == "PIX" ? request : await Reserve(meio);
                var tickets = await Task.WhenAll(Claim(req), Claim(req));
                var ticket = tickets.Single(x => x is not null)!;
                Check(tickets.Count(x => x is not null) == 1 &&
                    (await Read(req)).Estado == "ReconciliacaoPendente" && await Claim(req) is null,
                    "Ticket unico e estado incerto duravel " + meio);
                var id = "pay_" + meio;
                firstPayment ??= id;
                var fake = new FakeTransport(p => Response(p, id));
                var client = Client(fake);
                var response = await client.SimularAsync(ticket, default);
                var payload = fake.Payload!;
                using var json = JsonDocument.Parse(JsonSerializer.SerializeToUtf8Bytes(payload));
                var keys = json.RootElement.EnumerateObject().Select(x => x.Name).Order().ToArray();
                Check(fake.Calls == 1 && payload.BillingType == meio && payload.Value == 89.90m &&
                    payload.DueDate == "2027-01-15" && payload.ExternalReference == "pvh-" + req.ToString("N") &&
                    keys.SequenceEqual(new[] { "billingType", "customer", "dueDate", "externalReference", "value" }),
                    "Contrato avulso sem dados de cartao " + meio);
                await Reject(() => client.SimularAsync(ticket, default), "Ticket consumido impede reenvio " + meio);
                Check(fake.Calls == 1 &&
                    await Link(req, response) == AsaasProductionReferenceOutcome.CorrespondenciaUnica &&
                    (await Read(req)).CobrancaAsaasId == id, "Vinculo exato da resposta simulada " + meio);
                var updated = (await Read(req)).AtualizadoEmUtc;
                Check(await Link(req, response) == AsaasProductionReferenceOutcome.CorrespondenciaUnica &&
                    (await Read(req)).AtualizadoEmUtc == updated, "Replay de vinculo sem UPDATE " + meio);
            }

            var raceReq = await Reserve("PIX");
            var raceTicket = (await Claim(raceReq))!;
            var raceFake = new FakeTransport(p => Response(p, "pay_race"));
            async Task<AsaasProductionEmissaoObservation?> Attempt()
            {
                try { return await Client(raceFake).SimularAsync(raceTicket, default); }
                catch (InvalidOperationException) { return null; }
            }
            var attempts = await Task.WhenAll(Task.Run(Attempt), Task.Run(Attempt));
            Check(attempts.Count(x => x is not null) == 1 && raceFake.Calls == 1 &&
                (await Read(raceReq)).Estado == "ReconciliacaoPendente",
                "Consumo concorrente chama transporte ficticio uma vez");
            var configReq = await Reserve("PIX");
            var configTicket = (await Claim(configReq))!;
            var configFake = new FakeTransport(p => Response(p, "pay_config"));
            await Reject(() => Client(configFake, Config(dbId, Guid.NewGuid())).SimularAsync(configTicket, default),
                "Identidade config divergente bloqueia transporte");
            await Reject(() => Client(configFake, Config(dbId, account, optIn: false)).SimularAsync(configTicket, default),
                "Sem opt-in sintetico bloqueia transporte");
            await Reject(() => Client(configFake, Config(dbId, account, active: true)).SimularAsync(configTicket, default),
                "Production ativa bloqueia simulacao");
            await Reject(() => Client(configFake, Config(dbId, account, key: "$aact_prod_fake_not_a_secret")).SimularAsync(configTicket, default),
                "Chave API nao permitida no transporte ficticio");
            Check(configFake.Calls == 0, "Configuracoes rejeitadas nao invocam transporte");

            var failureReq = await Reserve("BOLETO");
            var failureTicket = (await Claim(failureReq))!;
            var failing = new FakeTransport(_ => throw new TimeoutException("Ficticio"));
            await Reject(() => Client(failing).SimularAsync(failureTicket, default), "Timeout deixa resultado incerto");
            await Reject(() => Client(failing).SimularAsync(failureTicket, default), "Timeout nao libera reenvio");
            Check(failing.Calls == 1 && await Claim(failureReq) is null &&
                (await Read(failureReq)).CobrancaAsaasId is null, "Timeout sem novo ticket nem vinculo");

            var cases = new (string Label, Func<AsaasCobrancaAvulsaPayload, byte[]> Response)[]
            {
                ("Valor divergente", p => Response(p, "pay_bad", value: 89.91m)),
                ("Referencia divergente", p => Response(p, "pay_bad", reference: "pvh-other")),
                ("Cliente divergente", p => Response(p, "pay_bad", customer: "cus_other")),
                ("Meio divergente", p => Response(p, "pay_bad", method: "BOLETO")),
                ("Exclusao", p => Response(p, "pay_bad", deleted: true)),
                ("Status nao pendente", p => Response(p, "pay_bad", status: "RECEIVED")),
                ("Id invalido", p => Response(p, "cus_wrong")),
                ("URL nao ficticia", p => Response(p, "pay_bad", url: "https://www.example.com/invoice/pay_bad")),
                ("URL trocada", p => Response(p, "pay_bad", url: "https://checkout.synthetic.invalid/invoice/pay_other")),
                ("JSON malformado", _ => Encoding.UTF8.GetBytes("{malformed")),
                ("JSON ambiguo", p => Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(Response(p, "pay_bad"))
                    .Replace("\"id\":\"pay_bad\"", "\"id\":\"pay_bad\",\"id\":\"pay_other\""))),
                ("Resposta acima do limite", _ => new byte[65537])
            };
            foreach (var item in cases)
            {
                var req = await Reserve("PIX");
                var ticket = (await Claim(req))!;
                var transport = new FakeTransport(item.Response);
                await Reject(() => Client(transport).SimularAsync(ticket, default), item.Label + " rejeitado");
                Check(transport.Calls == 1 && await Claim(req) is null &&
                    (await Read(req)).Estado == "ReconciliacaoPendente", item.Label + " preserva incerto");
            }

            var duplicateReq = await Reserve("PIX");
            var duplicateReceipt = await Client(new FakeTransport(p => Response(p, firstPayment!)))
                .SimularAsync((await Claim(duplicateReq))!, default);
            await Reject(() => Link(duplicateReq, duplicateReceipt), "Pagamento remoto ja vinculado a outra origem bloqueado");
            var driftReq = await Reserve("PIX");
            var driftReceipt = await Client(new FakeTransport(p => Response(p, "pay_drift")))
                .SimularAsync((await Claim(driftReq))!, default);
            await Reject(() => Link(duplicateReq, driftReceipt), "Recibo de outra reserva bloqueado");
            var drift = await Read(driftReq);
            await fixture.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE dbo.AsaasCobrancaVinculo SET Valor=90.00 WHERE Id={drift.Id}");
            await Reject(() => Link(driftReq, driftReceipt), "Drift local apos simulacao bloqueia vinculo");
            Check((await Read(driftReq)).CobrancaAsaasId is null &&
                await fixture.AsaasCobrancas.CountAsync(x => x.CobrancaAsaasId != null) == 3 &&
                !await fixture.AsaasBaixas.AnyAsync() && !await fixture.Pagamentos.AnyAsync(),
                "Somente tres vinculos ficticios, sem baixa ou pagamentos");
        }
        finally { await fixture.Database.EnsureDeletedAsync(); }
    }
}