using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

internal static class FinanceiroBeneficiarioConsultaTests
{
    private static void Check(bool result, string name)
    {
        if (!result) throw new Exception("FAIL: " + name);
        Console.WriteLine("PASS: " + name);
    }
    public static async Task Run()
    {
        var database = "PVHSAUDE_FinBenef_" + Guid.NewGuid().ToString("N")[..9];
        var options = new DbContextOptionsBuilder<Context>().UseSqlServer(
            "Server=(localdb)\\MSSQLLocalDB;Database=" + database +
            ";Integrated Security=True;TrustServerCertificate=True;Connect Timeout=20").Options;
        await using var db = new Context(options, null!);
        try
        {
            await db.Database.MigrateAsync();
            Check(db.Database.GetDbConnection().Database == database, "Consulta de beneficiario usa somente LocalDB isolado");
            var hoje = DateTime.UtcNow.AddHours(-4).Date;
            var plano = new Plano("Plano familiar", null, 100m, Periodicidade.Mensal, null);
            var titular = new Beneficiario("Titular", "52998224725", new DateTime(1980,1,1), plano.Id, hoje, hoje.AddYears(1));
            var outro = new Beneficiario("Outro", "11122233344", new DateTime(1982,1,1), plano.Id, hoje, hoje.AddYears(1));
            var dependente = new Dependente(titular.Id, "Dependente", "12345678909", new DateTime(2001,2,3), GrauParentesco.Filho);
            var loginTitular = new Usuario { Role = Role.Beneficiario, Ativo = true, BeneficiarioId = titular.Id, CpfSolicitado = titular.Cpf };
            var loginDependente = new Usuario { Role = Role.Beneficiario, Ativo = true, BeneficiarioId = titular.Id, CpfSolicitado = dependente.Cpf };
            var loginFalso = new Usuario { Role = Role.Beneficiario, Ativo = true, BeneficiarioId = titular.Id, CpfSolicitado = "99999999999" };
            var loginBloqueado = new Usuario { Role = Role.Beneficiario, Ativo = false, BeneficiarioId = titular.Id, CpfSolicitado = "22233344455" };
            var loginOutro = new Usuario { Role = Role.Beneficiario, Ativo = true, BeneficiarioId = outro.Id, CpfSolicitado = outro.Cpf };
            var contrato = new Contrato("FAM-01", titular.Id, plano.Id, 100m, Periodicidade.Mensal, hoje, hoje.AddDays(5));
            var contratoOutro = new Contrato("FAM-02", outro.Id, plano.Id, 100m, Periodicidade.Mensal, hoje, hoje.AddDays(5));
            var parcela = new Mensalidade(contrato, 1);
            var parcelaOutra = new Mensalidade(contratoOutro, 1);
            foreach (var conta in new[] { loginTitular, loginDependente, loginFalso, loginBloqueado, loginOutro })
            {
                conta.Email = "teste-" + conta.Id.ToString("N") + "@example.invalid";
                conta.EmailNormalizado = conta.Email.ToUpperInvariant();
            }
            db.AddRange(plano, titular, outro, dependente, loginTitular, loginDependente, loginFalso,
                loginBloqueado, loginOutro, contrato, contratoOutro, parcela, parcelaOutra);
            await db.SaveChangesAsync();
            var service = new FinanceiroBeneficiarioConsultaService(db);
            var a = await service.ConsultarAsync(loginTitular.Id, default);
            Check(a is { EhDependente: false, PagamentoOnlineHabilitado: false } && a.Mensalidades.Count == 1,
                "Titular visualiza so seu contrato e pagamento permanece desligado");
            Check(a!.Mensalidades[0].Saldo == 100m && a.Mensalidades[0].Situacao == "Pendente",
                "Mensalidade sem baixa mostra saldo pendente");
            var d = await service.ConsultarAsync(loginDependente.Id, default);
            Check(d is { EhDependente: true } && d.Mensalidades.Single().Id == parcela.Id,
                "Dependente autenticado consulta somente plano vinculado");
            Check(await service.ConsultarAsync(loginFalso.Id, default) is null,
                "CPF alheio nao acessa dados do titular");
            Check(await service.ConsultarAsync(loginBloqueado.Id, default) is null,
                "Conta bloqueada nao consulta financeiro");
            Check((await service.ConsultarAsync(loginOutro.Id, default))!.Mensalidades.Single().Id == parcelaOutra.Id,
                "Titulares distintos permanecem isolados");
            Check(await service.ConsultarAsync(Guid.Empty, default) is null,
                "Identificador de login invalido e bloqueado");
            Check(await db.Pagamentos.CountAsync() == 0 && await db.AsaasCobrancas.CountAsync() == 0,
                "Consultas nao criam pagamentos nem cobranças");
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}
