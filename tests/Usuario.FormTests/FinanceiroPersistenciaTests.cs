using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;
using PVHSAUDE.Domain.Services;

public static class FinanceiroPersistenciaTests
{
    public static async Task Run()
    {
        const string banco = "PVHSAUDE_Homologacao_040109_20261203";
        var options = new DbContextOptionsBuilder<Context>()
            .UseSqlServer(@"Server=(localdb)\MSSQLLocalDB;Database=" + banco + ";Integrated Security=True;TrustServerCertificate=True").Options;
        await using var db = new Context(options, null!);
        await db.Database.OpenConnectionAsync();
        if (db.Database.GetDbConnection().Database != banco)
            throw new InvalidOperationException("Banco inesperado.");
        await using var tx = await db.Database.BeginTransactionAsync();
        if (await db.Contratos.AnyAsync() || await db.Mensalidades.AnyAsync() ||
            await db.Pagamentos.AnyAsync() || await db.Beneficiarios.AnyAsync() ||
            await db.Planos.AnyAsync() || await db.Set<Usuario>().AnyAsync())
            throw new InvalidOperationException("Banco de teste deve estar vazio.");
        int total = 0;
        void Check(bool ok, string nome) { if (!ok) throw new Exception(nome); total++; Console.WriteLine("PASS " + nome); }
        var dia = new DateTime(2026,1,31);
        var agora = new DateTimeOffset(dia, TimeSpan.Zero);
        var plano = new Plano("Plano teste",null,100,Periodicidade.Mensal,null);
        var beneficiario = new Beneficiario("Beneficiario teste","00000000000",new DateTime(1990,1,1),plano.Id,dia,dia.AddYears(1));
        var usuario = new Usuario { NomeCompleto="Operador teste",Email="financeiro@example.invalid",EmailNormalizado="FINANCEIRO@EXAMPLE.INVALID",SenhaHash="TESTE-SEM-LOGIN",Role=Role.Administrador,Ativo=false };
        db.AddRange(plano,beneficiario,usuario);
        await db.SaveChangesAsync();
        var contrato = new Contrato("TESTE-FINANCEIRO",beneficiario.Id,plano.Id,100,Periodicidade.Mensal,dia,dia);
        var mensalidade = new Mensalidade(contrato,1);
        var a = new Pagamento(mensalidade,60,dia,"PIX",usuario.Id,agora);
        var b = new Pagamento(mensalidade,40,dia,"Cartao",usuario.Id,agora);
        db.AddRange(contrato,mensalidade,a,b);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var m = await db.Mensalidades.Include(x=>x.Contrato).SingleAsync();
        var pagamentos = await db.Pagamentos.ToListAsync();
        Check(m.Contrato.Numero == contrato.Numero && m.Valor == 100,"Contrato e mensalidade persistidos");
        Check(pagamentos.Count == 2 && pagamentos.All(x=>x.RegistradoPorId == usuario.Id),"Pagamentos e responsavel persistidos");
        Check(RegraFinanceira.Avaliar(m,pagamentos,dia).Situacao == StatusPagamento.Pago,"Quitacao recuperada");
        var estorno = pagamentos.Single(x=>x.Id==a.Id);
        estorno.Estornar(usuario.Id,agora.AddMinutes(1),"Estorno teste");
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        pagamentos = await db.Pagamentos.ToListAsync();
        Check(RegraFinanceira.Avaliar(m,pagamentos,dia).Saldo == 60,"Saldo apos estorno persistido");
        Check(pagamentos.Single(x=>x.Id==a.Id).MotivoEstorno == "Estorno teste","Auditoria estorno persistida");
        var segundo = pagamentos.Single(x=>x.Id==b.Id);
        segundo.Estornar(usuario.Id,agora.AddMinutes(2),"Segundo estorno teste");
        await db.SaveChangesAsync();
        RegraFinanceira.ValidarCancelamento(m,pagamentos,dia);
        db.Mensalidades.Attach(m);
        m.Cancelar(usuario.Id,agora.AddMinutes(3),"Cancelamento teste");
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var cancelada = await db.Mensalidades.Include(x=>x.Contrato).SingleAsync();
        Check(cancelada.CanceladoPorId==usuario.Id && cancelada.CanceladoEmUtc.HasValue &&
            cancelada.MotivoCancelamento=="Cancelamento teste","Auditoria cancelamento persistida");
        Check(RegraFinanceira.Avaliar(cancelada,await db.Pagamentos.ToListAsync(),dia).Situacao==StatusPagamento.Cancelado,
            "Situacao cancelada recuperada");
        await tx.RollbackAsync();
        db.ChangeTracker.Clear();
        Check(!await db.Contratos.AnyAsync() && !await db.Mensalidades.AnyAsync() && !await db.Pagamentos.AnyAsync(),"Rollback dos dados financeiros");
        Check(!await db.Beneficiarios.AnyAsync() && !await db.Planos.AnyAsync() && !await db.Set<Usuario>().AnyAsync(),"Rollback dos dados auxiliares");
        Console.WriteLine($"TOTAL PERSISTENCIA: {total}");
    }
}
