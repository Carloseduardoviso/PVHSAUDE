namespace PVHSAUDE.Api.Services;

/// <summary>
/// Verifica linha digitavel de boleto bancario de cobranca (47 digitos).
/// Nao valida a quitacao e nao substitui a conciliacao autenticada no Asaas.
/// Boletos de arrecadacao de 48 digitos nao fazem parte deste fluxo.
/// </summary>
public static class AsaasBoletoLinhaValidator
{
    public static bool Valida(string? linha)
    {
        if (string.IsNullOrWhiteSpace(linha) || linha.Length > 100) return false;
        Span<char> digitos = stackalloc char[47];
        var total = 0;
        foreach (var c in linha)
        {
            if (c is >= '0' and <= '9')
            {
                if (total == digitos.Length) return false;
                digitos[total++] = c;
            }
            else if (c is not (' ' or '.' or '-')) return false;
        }
        if (total != 47) return false;
        var d = digitos;
        // Campos 1, 2 e 3 contem seus proprios DVs (modulo 10).
        if (Modulo10(d[..9]) != d[9] - '0' ||
            Modulo10(d.Slice(10, 10)) != d[20] - '0' ||
            Modulo10(d.Slice(21, 10)) != d[31] - '0') return false;

        // Reconstrucao do codigo de barras de 44 digitos para verificar o DV geral.
        Span<char> codigoBarras = stackalloc char[44];
        d[..4].CopyTo(codigoBarras);
        codigoBarras[4] = d[32];
        d.Slice(33, 14).CopyTo(codigoBarras[5..]);
        d.Slice(4, 5).CopyTo(codigoBarras[19..]);
        d.Slice(10, 10).CopyTo(codigoBarras[24..]);
        d.Slice(21, 10).CopyTo(codigoBarras[34..]);
        return Modulo11(codigoBarras) == codigoBarras[4] - '0';
    }

    private static int Modulo10(ReadOnlySpan<char> campo)
    {
        var soma = 0;
        var fator = 2;
        for (var i = campo.Length - 1; i >= 0; i--)
        {
            var produto = (campo[i] - '0') * fator;
            soma += produto / 10 + produto % 10;
            fator = fator == 2 ? 1 : 2;
        }
        return (10 - soma % 10) % 10;
    }

    private static int Modulo11(ReadOnlySpan<char> codigo)
    {
        var soma = 0;
        var fator = 2;
        for (var i = codigo.Length - 1; i >= 0; i--)
        {
            if (i == 4) continue;
            soma += (codigo[i] - '0') * fator;
            fator = fator == 9 ? 2 : fator + 1;
        }
        var digito = 11 - soma % 11;
        return digito is 0 or 10 or 11 ? 1 : digito;
    }
}
