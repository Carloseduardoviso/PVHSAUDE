using Microsoft.AspNetCore.DataProtection;
using PVHSAUDE.Api.Services;

internal static class CarteirinhaTokenTests
{
    public static void Run()
    {
        var provider = new EphemeralDataProtectionProvider();
        var tokens = new CarteirinhaToken(provider);
        var id = Guid.NewGuid();
        var token = tokens.Emitir(id, "TESTE-001");
        var lido = tokens.Ler(token);
        Check(lido?.Id == id && lido.Codigo == "TESTE-001", "Token legítimo");
        var alterado = (token[0] == 'A' ? "B" : "A") + token[1..];
        Check(tokens.Ler(alterado) is null, "Token adulterado");
        Check(tokens.Ler("") is null, "Token vazio");
        Check(tokens.Ler(new string('A', 4097)) is null, "Token acima do limite");
        Check(new CarteirinhaToken(new EphemeralDataProtectionProvider()).Ler(token) is null, "Chave diferente");
        var protector = provider.CreateProtector("PVHSAUDE.Carteirinha.Validacao.v1").ToTimeLimitedDataProtector();
        var expirado = protector.Protect(System.Text.Json.JsonSerializer.Serialize(new CarteirinhaToken.Identificacao(id, "TESTE-001")), DateTimeOffset.UtcNow.AddMinutes(-1));
        Check(tokens.Ler(expirado) is null, "Token expirado");
        var invalido = protector.Protect("nao-json", TimeSpan.FromMinutes(5));
        Check(tokens.Ler(invalido) is null, "Conteúdo inválido");
    }
    private static void Check(bool ok, string nome)
    {
        if (!ok) throw new Exception("FAIL: " + nome);
        Console.WriteLine("PASS: " + nome);
    }
}
