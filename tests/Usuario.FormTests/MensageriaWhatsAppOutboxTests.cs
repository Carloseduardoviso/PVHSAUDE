using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using PVHSAUDE.Domain.Entities;

internal static class MensageriaWhatsAppOutboxTests
{
    public static async Task Run()
    {
        var id = Guid.NewGuid();
        var first = new MensagemWhatsAppOutbox(id, "PagamentoConfirmado", "5569999999999", "pagamento_confirmado", true);
        var repeated = new MensagemWhatsAppOutbox(id, "PagamentoConfirmado", "5569999999999", "pagamento_confirmado", true);
        Check(first.ChaveIdempotencia == repeated.ChaveIdempotencia && first.ChaveIdempotencia.Length == 64,
            "mesmo evento e destinatario compartilham chave deterministica");
        Check(first.ChaveIdempotencia != new MensagemWhatsAppOutbox(id, "PagamentoEstornado", "5569999999999", "estorno", true).ChaveIdempotencia,
            "estorno tem chave independente da confirmacao");
        Check(first.ChaveIdempotencia != new MensagemWhatsAppOutbox(id, "PagamentoConfirmado", "5569888888888", "pagamento_confirmado", true).ChaveIdempotencia,
            "destinatarios diferentes nao colidem");
        try { _ = new MensagemWhatsAppOutbox(id, "PagamentoConfirmado", "5569999999999", "pagamento", false); throw new Exception("Sem consentimento aceito."); }
        catch (InvalidOperationException) { Check(true, "sem consentimento nao cria intencao"); }
        try { _ = new MensagemWhatsAppOutbox(id, "QualquerEvento", "5569999999999", "pagamento", true); throw new Exception("Evento invalido aceito."); }
        catch (ArgumentException) { Check(true, "eventos desconhecidos rejeitados"); }
        var dbName = "PVHSAUDE_WHATSAPP_OUTBOX_TEST_" + Guid.NewGuid().ToString("N");
        var cs = "Server=(localdb)\\MSSQLLocalDB;Database=" + dbName + ";Integrated Security=True;TrustServerCertificate=True";
        var options = new DbContextOptionsBuilder<Context>().UseSqlServer(cs).Options;
        await using var db = new Context(options, null!);
        try
        {
            await db.Database.MigrateAsync();
            Check(await db.Database.CanConnectAsync(), "migrations aplicadas somente em LocalDB temporario");
            db.MensagensWhatsAppOutbox.Add(first);
            await db.SaveChangesAsync();
            Check(await db.MensagensWhatsAppOutbox.CountAsync() == 1, "intencao persiste em estado pendente");
            db.MensagensWhatsAppOutbox.Add(repeated);
            try { await db.SaveChangesAsync(); throw new Exception("SQL aceitou envio duplicado."); }
            catch (DbUpdateException ex) when (ex.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 })
            { Check(true, "indice unico SQL rejeita evento e destinatario repetidos"); }
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception("Mensageria WhatsApp: " + message);
        Console.WriteLine("PASS: WhatsApp outbox - " + message);
    }
}
