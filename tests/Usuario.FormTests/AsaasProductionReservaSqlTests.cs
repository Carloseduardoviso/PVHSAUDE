using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class AsaasProductionReservaSqlTests
{
    public static void RunGuard()
    {
        var name = "PVHSAUDE_AsaasProductionTeste_" + Guid.NewGuid().ToString("N");
        foreach (var (server, nameCandidate, expected) in new (string, string, bool)[]
        {
            (@"(localdb)\MSSQLLocalDB", name, true),
            ("localhost", name, false),
            (@"(localdb)\Other", name, false),
            (@"(localdb)\MSSQLLocalDB", "PVHSAUDE", false),
            (@"(localdb)\MSSQLLocalDB", name + "_copy", false),
            (@"(localdb)\MSSQLLocalDB", "PVHSAUDE_AsaasProductionTeste_" + Guid.Empty.ToString("N"), false),
        })
        {
            if (AsaasProductionReservaEnsaioStore.BancoDescartavel(server, nameCandidate) != expected)
                throw new Exception("FAIL: seletor SQL descartavel");
            Console.WriteLine("PASS: seletor SQL descartavel " + expected);
        }
        // Testa o ponto de entrada real, sem abrir conexao: destino nao descartavel
        // tem de ser rejeitado antes de BeginTransactionAsync, mesmo em Linux.
        var opts = new DbContextOptionsBuilder<Context>().UseSqlServer(
            "Server=example.invalid;Database=" + name + ";Integrated Security=True;Connect Timeout=1").Options;
        using var db = new Context(opts, null!);
        try
        {
            _ = new AsaasProductionReservaEnsaioStore(db, Guid.NewGuid(), Guid.NewGuid())
                .ReservarAdesaoAsync(Guid.NewGuid(), Guid.NewGuid(), 89.90m,
                    new DateTime(2027, 1, 15), "PIX", default).GetAwaiter().GetResult();
            throw new Exception("FAIL: destino externo nao foi bloqueado");
        }
        catch (InvalidOperationException e) when (e.Message == "Ensaio Production exige LocalDB descartavel sem credenciais.")
        {
            if (db.Database.GetDbConnection().State != System.Data.ConnectionState.Closed)
                throw new Exception("FAIL: SQL externo abriu conexao");
            Console.WriteLine("PASS: entrada de reserva barra destino externo antes de SQL");
        }
    }

    public static async Task Run()
    {
        static void Check(bool ok, string label)
        {
            if (!ok) throw new Exception("FAIL: " + label);
            Console.WriteLine("PASS: " + label);
        }
        static async Task Reject(Func<Task> action, string label)
        {
            try { await action(); throw new Exception("FAIL: " + label); }
            catch (InvalidOperationException) { Console.WriteLine("PASS: " + label); }
        }

        var database = "PVHSAUDE_AsaasProductionTeste_" + Guid.NewGuid().ToString("N");
        var cs = "Server=(localdb)\\MSSQLLocalDB;Database=" + database +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20";
        var options = new DbContextOptionsBuilder<Context>().UseSqlServer(cs).Options;
        await using var fixture = new Context(options, null!);
        var dbId = Guid.NewGuid();
        var accountId = Guid.NewGuid();
        var adesao = new IntencaoVenda("Sintetico", "sintetico@example.invalid", "", "00000000000",
            Guid.NewGuid(), "Plano ficticio", 89.90m, 0, "", "");
        var vencimento = new DateTime(2027, 1, 15);
        async Task<Guid> Reserve(Guid id, Guid identity, Guid account, decimal value = 89.90m)
        {
            await using var ctx = new Context(options, null!);
            return await new AsaasProductionReservaEnsaioStore(ctx, identity, account)
                .ReservarAdesaoAsync(id, adesao.Id, value, vencimento, "PIX", default);
        }
        async Task<bool> Claim(Guid id)
        {
            await using var ctx = new Context(options, null!);
            return await new AsaasProductionReservaEnsaioStore(ctx, dbId, accountId)
                .PrepararReconciliacaoAsync(id, default);
        }
        try
        {
            await fixture.Database.MigrateAsync();
            await Reject(() => Reserve(Guid.NewGuid(), dbId, accountId), "Sem marcador nao ha reserva");
            await fixture.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO dbo.AsaasAmbienteBanco (Id, AmbienteAsaas, DatabaseIdentity, ContaAsaasIdentidade) VALUES (1, {"Sandbox"}, {dbId}, {accountId})");
            await Reject(() => Reserve(Guid.NewGuid(), dbId, accountId), "Marcador Sandbox bloqueia Production");
            await fixture.Database.ExecuteSqlRawAsync(
                "UPDATE dbo.AsaasAmbienteBanco SET AmbienteAsaas='Production' WHERE Id=1");
            // Plano persistido e origem financeira sintetica.
            var plano = new Plano("Plano ficticio", null, 89.90m, Periodicidade.Mensal, null);
            adesao = new IntencaoVenda("Sintetico", "sintetico@example.invalid", "", "00000000000",
                plano.Id, plano.Nome, 89.90m, 0, "", "");
            fixture.AddRange(plano, adesao);
            var cliente = AsaasClienteVinculo.CriarParaAmbiente("Production", null, adesao.Id);
            cliente.VincularCliente("cus_synthetic");
            fixture.Add(cliente);
            await fixture.SaveChangesAsync();
            var id = Guid.NewGuid();
            await Reject(() => Reserve(id, Guid.NewGuid(), accountId), "Marcador de banco divergente bloqueia");
            await Reject(() => Reserve(id, dbId, Guid.NewGuid()), "Marcador de conta divergente bloqueia");
            await Reject(() => Reserve(id, dbId, accountId, 1m), "Valor diferente da adesao bloqueia");
            Check(await fixture.AsaasCobrancas.CountAsync() == 0, "Rejeicoes sem reserva persistida");
            var same = await Task.WhenAll(Reserve(id, dbId, accountId), Reserve(id, dbId, accountId));
            Check(same[0] == same[1], "Reservas simultaneas tem mesmo identificador");
            await Reject(() => Reserve(Guid.NewGuid(), dbId, accountId), "Outra solicitacao da mesma origem bloqueada");
            var claims = await Task.WhenAll(Claim(id), Claim(id));
            Check(claims.Count(x => x) == 1, "Apenas uma transicao duravel para reconciliacao");
            var registro = await fixture.AsaasCobrancas.AsNoTracking().SingleAsync();
            Check(registro.AmbienteAsaas == "Production" && registro.Estado == "ReconciliacaoPendente" &&
                registro.CobrancaAsaasId is null, "Estado Production incerto persistido sem pagamento");
            Check(!await Claim(id), "Reinicio nunca reabre primeira tentativa");
            Check(await fixture.AsaasBaixas.CountAsync() == 0, "Sem baixa financeira");

            // Mensalidades avulsas Production: origem, titular e saldo persistidos.
            var titular = new Beneficiario("Titular sintetico", "00000000001", new DateTime(1980, 1, 1),
                plano.Id, new DateTime(2027, 1, 1), new DateTime(2028, 1, 1));
            var outro = new Beneficiario("Outro sintetico", "00000000002", new DateTime(1980, 1, 1),
                plano.Id, new DateTime(2027, 1, 1), new DateTime(2028, 1, 1));
            titular.DefinirCodigo("TM001/2027");
            outro.DefinirCodigo("TM002/2027");
            var usuario = new Usuario { Role = Role.Beneficiario, Ativo = true, BeneficiarioId = titular.Id,
                CpfSolicitado = titular.Cpf, Email = "financeiro-sintetico@example.invalid",
                EmailNormalizado = "FINANCEIRO-SINTETICO@EXAMPLE.INVALID" };
            var contrato = new Contrato("TEST-MENS-01", titular.Id, plano.Id, 100m, Periodicidade.Mensal,
                new DateTime(2027, 1, 1), vencimento);
            var contratoOutro = new Contrato("TEST-MENS-02", outro.Id, plano.Id, 100m, Periodicidade.Mensal,
                new DateTime(2027, 1, 1), vencimento);
            var parcela = new Mensalidade(contrato, 1);
            var drift = new Mensalidade(contrato, 2);
            var paga = new Mensalidade(contrato, 3);
            var cancelada = new Mensalidade(contrato, 4);
            cancelada.Cancelar(new DateTime(2027, 1, 2));
            var origemOutro = new Mensalidade(contratoOutro, 1);
            var contratoCancelado = new Contrato("TEST-MENS-03", titular.Id, plano.Id, 100m, Periodicidade.Mensal,
                new DateTime(2027, 1, 1), vencimento);
            var parcelaContratoCancelado = new Mensalidade(contratoCancelado, 1);
            contratoCancelado.Cancelar(new DateTime(2027, 1, 2));
            var ausente = new Mensalidade(contrato, 99);
            var clienteTitular = AsaasClienteVinculo.CriarParaAmbiente("Production", titular.Id, null);
            clienteTitular.VincularCliente("cus_synthetic_mens");
            var clienteOutro = new AsaasClienteVinculo(outro.Id, null); // Sandbox deve ser recusado.
            clienteOutro.VincularCliente("cus_synthetic_outro");
            var instante = new DateTimeOffset(new DateTime(2027, 1, 5), TimeSpan.Zero);
            var parcial = new Pagamento(parcela, 30m, instante.Date, "SINTETICO", usuario.Id, instante);
            var estornado = new Pagamento(parcela, 10m, instante.Date, "SINTETICO", usuario.Id, instante);
            estornado.Estornar(usuario.Id, instante.AddMinutes(1), "Ensaio");
            var quitacao = new Pagamento(paga, 100m, instante.Date, "SINTETICO", usuario.Id, instante);
            fixture.AddRange(titular, outro, usuario, contrato, contratoOutro, parcela, drift, paga,
                cancelada, origemOutro, contratoCancelado, parcelaContratoCancelado, clienteTitular, clienteOutro, parcial, estornado, quitacao);
            await fixture.SaveChangesAsync();
            async Task<Guid> ReserveMens(Guid req, Mensalidade mensalidade, Guid titularEsperado,
                decimal valor, DateTime? data = null, string meio = "PIX")
            {
                await using var ctx = new Context(options, null!);
                return await new AsaasProductionReservaEnsaioStore(ctx, dbId, accountId)
                    .ReservarMensalidadeAsync(req, mensalidade.Id, titularEsperado, valor,
                        data ?? mensalidade.DataVencimento, meio, default);
            }

            var reqMens = Guid.NewGuid();
            await Reject(() => ReserveMens(reqMens, parcela, outro.Id, 70m),
                "Mensalidade bloqueia titular divergente");
            await Reject(() => ReserveMens(reqMens, parcela, Guid.Empty, 70m),
                "Mensalidade bloqueia titular vazio");
            await Reject(() => ReserveMens(reqMens, parcela, titular.Id, 100m),
                "Mensalidade bloqueia valor bruto quando saldo parcial");
            await Reject(() => ReserveMens(reqMens, parcela, titular.Id, 60m),
                "Mensalidade bloqueia saldo incorreto incluindo estorno");
            await Reject(() => ReserveMens(reqMens, parcela, titular.Id, 70m, parcela.DataVencimento.AddDays(1)),
                "Mensalidade bloqueia vencimento divergente");
            await Reject(() => ReserveMens(Guid.NewGuid(), origemOutro, outro.Id, 100m),
                "Mensalidade nao reutiliza cliente Sandbox");
            await Reject(() => ReserveMens(Guid.NewGuid(), paga, titular.Id, 100m),
                "Mensalidade quitada bloqueada");
            await Reject(() => ReserveMens(Guid.NewGuid(), cancelada, titular.Id, 100m),
                "Mensalidade cancelada bloqueada");
            await Reject(() => ReserveMens(Guid.NewGuid(), parcelaContratoCancelado, titular.Id, 100m),
                "Contrato cancelado bloqueia mensalidade nao cancelada");
            await Reject(() => ReserveMens(Guid.NewGuid(), ausente, titular.Id, 100m),
                "Mensalidade inexistente bloqueada");
            await Reject(() => ReserveMens(id, parcela, titular.Id, 70m),
                "Solicitacao de adesao nao pode ser reaproveitada por mensalidade");
            Check(await fixture.AsaasCobrancas.CountAsync() == 1,
                "Rejeicoes de mensalidade nao persistem cobrancas");
            var concorrentes = await Task.WhenAll(
                ReserveMens(reqMens, parcela, titular.Id, 70m),
                ReserveMens(reqMens, parcela, titular.Id, 70m));
            Check(concorrentes[0] == concorrentes[1], "Mensalidade concorrente reserva uma unica cobranca");
            await Reject(() => ReserveMens(Guid.NewGuid(), parcela, titular.Id, 70m),
                "Outra solicitacao da mesma mensalidade bloqueada");
            await Reject(() => ReserveMens(reqMens, parcela, titular.Id, 70m, meio: "BOLETO"),
                "Reserva de mensalidade nao admite alteracao do meio");

            var mensClaims = await Task.WhenAll(Claim(reqMens), Claim(reqMens));
            Check(mensClaims.Count(x => x) == 1, "Mensalidade tem uma unica transicao duravel");
            Check(!await Claim(reqMens), "Mensalidade incerta nao reabre nova tentativa");
            var mensalidadeReservada = await fixture.AsaasCobrancas.AsNoTracking()
                .SingleAsync(x => x.SolicitacaoId == reqMens);
            Check(mensalidadeReservada.MensalidadeId == parcela.Id &&
                mensalidadeReservada.IntencaoVendaId is null &&
                mensalidadeReservada.AmbienteAsaas == "Production" &&
                mensalidadeReservada.Valor == 70m &&
                mensalidadeReservada.Vencimento == parcela.DataVencimento &&
                mensalidadeReservada.Estado == "ReconciliacaoPendente" &&
                mensalidadeReservada.CobrancaAsaasId is null, "Reserva de mensalidade sem envio ou vinculo externo");

            var reqDrift = Guid.NewGuid();
            _ = await ReserveMens(reqDrift, drift, titular.Id, 100m);
            fixture.Add(new Pagamento(drift, 5m, instante.Date, "SINTETICO", usuario.Id, instante));
            await fixture.SaveChangesAsync();
            await Reject(() => Claim(reqDrift), "Pagamento posterior impede transicao de saldo obsoleto");
            Check((await fixture.AsaasCobrancas.AsNoTracking()
                .SingleAsync(x => x.SolicitacaoId == reqDrift)).Estado == "Pendente",
                "Falha de revalidacao preserva estado Pendente");
            Check(await fixture.Pagamentos.CountAsync() == 4 && await fixture.AsaasBaixas.CountAsync() == 0,
                "Somente pagamentos manuais da fixture, nenhuma baixa gerada pelo ensaio");
        }
        finally
        {
            await fixture.Database.EnsureDeletedAsync();
        }
    }
}
