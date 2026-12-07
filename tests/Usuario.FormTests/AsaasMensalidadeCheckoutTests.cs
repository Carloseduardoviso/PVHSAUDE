using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class AsaasMensalidadeCheckoutTests
{
    private static void Check(bool ok, string titulo)
    {
        if (!ok) throw new Exception("FAIL: " + titulo);
        Console.WriteLine("PASS: " + titulo);
    }
    public static async Task Run()
    {
        var banco = "PVHSAUDE_MensCheckout_" + Guid.NewGuid().ToString("N")[..9];
        var options = new DbContextOptionsBuilder<Context>().UseSqlServer(
            "Server=(localdb)\\MSSQLLocalDB;Database=" + banco +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
        await using var db = new Context(options, null!);
        try
        {
            await db.Database.MigrateAsync();
            Check(db.Database.GetDbConnection().Database == banco, "Checkout usa SQL isolado temporario");
            var hoje = DateTime.UtcNow.AddHours(-4).Date;
            var plano = new Plano("Plano", null, 100m, Periodicidade.Mensal, null);
            var titular = new Beneficiario("Titular", "52998224725", new DateTime(1980,1,1), plano.Id, hoje, hoje.AddYears(1));
            var outro = new Beneficiario("Outro", "11122233344", new DateTime(1982,1,1), plano.Id, hoje, hoje.AddYears(1));
            var dependente = new Dependente(titular.Id, "Dependente", "12345678909", new DateTime(2001,2,3), GrauParentesco.Filho);
            var conta = new Usuario { Role = Role.Beneficiario, Ativo = true, BeneficiarioId = titular.Id, CpfSolicitado = titular.Cpf };
            var contaDependente = new Usuario { Role = Role.Beneficiario, Ativo = true, BeneficiarioId = titular.Id, CpfSolicitado = dependente.Cpf };
            var contaOutro = new Usuario { Role = Role.Beneficiario, Ativo = true, BeneficiarioId = outro.Id, CpfSolicitado = outro.Cpf };
            foreach (var u in new[] {conta,contaDependente,contaOutro})
            { u.Email = $"checkout-{u.Id:N}@example.invalid"; u.EmailNormalizado = u.Email.ToUpperInvariant(); }
            var contrato = new Contrato("FAM-01", titular.Id, plano.Id, 100m, Periodicidade.Mensal, hoje, hoje.AddDays(5));
            var contratoOutro = new Contrato("FAM-02", outro.Id, plano.Id, 100m, Periodicidade.Mensal, hoje, hoje.AddDays(5));
            var parcela = new Mensalidade(contrato, 1);
            var outraParcela = new Mensalidade(contratoOutro, 1);
            db.AddRange(plano,titular,outro,dependente,conta,contaDependente,contaOutro,
                contrato,contratoOutro,parcela,outraParcela);
            await db.SaveChangesAsync();
            IConfiguration Config(bool optIn, bool writes = false) => new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string,string?> {
                    ["Asaas:Enabled"] = "true", ["Asaas:Environment"] = "Sandbox",
                    ["Asaas:SandboxWritesEnabled"] = writes.ToString(),
                    ["Asaas:SandboxMensalidadeCheckoutEnabled"] = optIn.ToString(),
                    ["Asaas:ApiKey"] = "chave-ficticia" }).Build();
            AsaasMensalidadeCheckoutService Service(bool optIn, bool writes = false) =>
                new(db, null!, null!, Config(optIn, writes));
            var fechado = Service(false);
            var resumo = await fechado.ResumoAsync(conta.Id, parcela.Id, default);
            Check(resumo is {Saldo:100m,EmissaoHabilitada:false,CobrancaExistente:false},
                "Titular ve saldo mas emissao permanece bloqueada");
            Check((await fechado.ResumoAsync(contaDependente.Id, parcela.Id, default))?.Saldo == 100m,
                "Dependente pode escolher no mesmo plano familiar");
            Check(await fechado.ResumoAsync(contaOutro.Id, parcela.Id, default) is null,
                "Outro titular nao acessa checkout de familia alheia");
            Check(await fechado.ResumoAsync(Guid.Empty, parcela.Id, default) is null,
                "Login invalido bloqueado");
            Check((await Service(true).ResumoAsync(conta.Id, parcela.Id, default))?.EmissaoHabilitada == false,
                "Opt-in sozinho nao habilita escrita Asaas");
            Check((await Service(true, true).ResumoAsync(conta.Id, parcela.Id, default))?.EmissaoHabilitada == true,
                "Emissao exige ambos gates de homologacao Sandbox");
            try { await fechado.ConfirmarAsync(conta.Id, parcela.Id, "CASH", default); throw new Exception("Meio invalido aceito"); }
            catch (ArgumentException) { Console.WriteLine("PASS: meio fora de PIX, BOLETO e CREDIT_CARD bloqueado"); }
            try { await fechado.ConfirmarAsync(conta.Id, parcela.Id, "PIX", default); throw new Exception("Cobranca criada com gate fechado"); }
            catch (InvalidOperationException) { Console.WriteLine("PASS: confirmacao nao contorna opt-in fechado"); }
            Check(await fechado.ConfirmarAsync(contaOutro.Id, parcela.Id, "PIX", default) is null,
                "Confirmacao de titular alheio rejeitada antes de escrita");
            var vinculo = new AsaasCobrancaVinculo(Guid.NewGuid(),parcela.Id,null,100m,parcela.DataVencimento,"PIX");
            db.AsaasCobrancas.Add(vinculo);
            await db.SaveChangesAsync();
            var reservado = await Service(true,true).ResumoAsync(conta.Id,parcela.Id,default);
            Check(reservado is {CobrancaExistente:true,EmissaoHabilitada:false,MeioExistente:"PIX"},
                "Vinculo preexistente trava novo pagamento mesmo com gate aberto");
            Check(await db.AsaasCobrancas.CountAsync() == 1 && await db.Pagamentos.CountAsync() == 0,
                "Testes nao criam outra cobranca nem pagamento manual");
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}
