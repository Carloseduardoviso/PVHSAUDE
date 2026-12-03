using Microsoft.AspNetCore.DataProtection;
using System.Text.Json;

namespace PVHSAUDE.Api.Services;

public sealed class CarteirinhaToken(IDataProtectionProvider provider)
{
    private readonly ITimeLimitedDataProtector protector = provider
        .CreateProtector("PVHSAUDE.Carteirinha.Validacao.v1").ToTimeLimitedDataProtector();

    public string Emitir(Guid id, string codigo)
    {
        if (id == Guid.Empty || string.IsNullOrWhiteSpace(codigo))
            throw new ArgumentException("Carteirinha invÃ¡lida.");
        return protector.Protect(JsonSerializer.Serialize(new Identificacao(id, codigo)), TimeSpan.FromMinutes(5));
    }

    public Identificacao? Ler(string token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 4096) return null;
        try
        {
            return JsonSerializer.Deserialize<Identificacao>(protector.Unprotect(token));
        }
        catch (System.Security.Cryptography.CryptographicException) { return null; }
        catch (JsonException) { return null; }
    }

    public sealed record Identificacao(Guid Id, string Codigo);
}

