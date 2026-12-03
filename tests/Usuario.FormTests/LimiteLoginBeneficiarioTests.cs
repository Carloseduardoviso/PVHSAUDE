using PVHSAUDE.Api.Services;

public static class LimiteLoginBeneficiarioTests
{
    public static void Run()
    {
        using var limite = new LimiteLoginBeneficiario();
        void Check(bool ok, string msg) { if (!ok) throw new Exception(msg); Console.WriteLine("PASS: " + msg); }
        Check(Enumerable.Range(0, 5).All(_ => limite.Permitir("12345678901")), "limite permite cinco tentativas");
        Check(!limite.Permitir("123.456.789-01"), "CPF formatado compartilha limite");
        Check(!limite.Permitir("12345678901"), "sexta tentativa rejeitada");
        Check(limite.Permitir("98765432100"), "outra conta tem limite independente");
        Check(!limite.Permitir("123"), "CPF incompleto rejeitado");
        using var paralelo = new LimiteLoginBeneficiario();
        var aceitas = 0;
        Parallel.For(0, 50, _ => { if (paralelo.Permitir("12345678901")) Interlocked.Increment(ref aceitas); });
        Check(aceitas == 5, "limite atomico em tentativas simultaneas");
    }
}
