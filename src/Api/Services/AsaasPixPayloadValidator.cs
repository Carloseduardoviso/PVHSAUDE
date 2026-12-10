namespace PVHSAUDE.Api.Services;

/// <summary>
/// Valida apenas a estrutura EMV/BR Code e CRC-16 do Pix retornado pelo Asaas.
/// Nao gera QR nem confirma recebimento. Sem enviar ou registrar o payload.
/// </summary>
public static class AsaasPixPayloadValidator
{
    public static bool Valido(string? payload)
    {
        if (string.IsNullOrWhiteSpace(payload) || payload.Length is < 30 or > 4096 ||
            payload.Any(c => c is < ' ' or > '~'))
            return false;

        var posicao = 0;
        var formato = false;
        var pix = false;
        var crcEncontrado = false;
        while (posicao + 4 <= payload.Length)
        {
            var inicio = posicao;
            if (!int.TryParse(payload.AsSpan(posicao, 2), out var id) ||
                !int.TryParse(payload.AsSpan(posicao + 2, 2), out var tamanho))
                return false;
            posicao += 4;
            if (posicao + tamanho > payload.Length) return false;
            var valor = payload.AsSpan(posicao, tamanho);
            posicao += tamanho;
            if (id == 0)
                formato = valor.SequenceEqual("01".AsSpan());
            if (id is >= 26 and <= 51 && valor.Contains("br.gov.bcb.pix".AsSpan(), StringComparison.OrdinalIgnoreCase))
                pix = true;
            if (id != 63) continue;

            if (crcEncontrado || tamanho != 4 || posicao != payload.Length ||
                !ushort.TryParse(valor, System.Globalization.NumberStyles.HexNumber,
                    System.Globalization.CultureInfo.InvariantCulture, out var esperado))
                return false;
            ushort crc = 0xFFFF;
            foreach (var c in payload.AsSpan(0, inicio + 4))
            {
                crc ^= (ushort)(c << 8);
                for (var bit = 0; bit < 8; bit++)
                    crc = (ushort)((crc & 0x8000) != 0 ? (crc << 1) ^ 0x1021 : crc << 1);
            }
            crcEncontrado = crc == esperado;
            break;
        }
        return posicao == payload.Length && formato && pix && crcEncontrado;
    }

    public static bool ExpiracaoValida(string? expirationDate, DateTimeOffset agora)
    {
        if (string.IsNullOrWhiteSpace(expirationDate)) return true;
        if (expirationDate.Length > 50) return false;
        // Datas sem fuso horario nao sao interpretadas como UTC por engano.
        if (DateOnly.TryParseExact(expirationDate, "yyyy-MM-dd",
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var dia))
            return dia >= DateOnly.FromDateTime(agora.UtcDateTime);
        // Exemplo oficial Asaas: "2022-06-24 23:59:59", sem deslocamento.
        // Tratar esse formato como horario civil de Sao Paulo, e nunca como fuso do servidor.
        if (DateTime.TryParseExact(expirationDate, "yyyy-MM-dd HH:mm:ss",
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var horario))
        {
            try
            {
                var zona = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
                if (zona.IsInvalidTime(horario) || zona.IsAmbiguousTime(horario)) return false;
                return TimeZoneInfo.ConvertTimeToUtc(
                    DateTime.SpecifyKind(horario, DateTimeKind.Unspecified), zona) > agora.UtcDateTime;
            }
            catch (TimeZoneNotFoundException) { return false; }
            catch (InvalidTimeZoneException) { return false; }
        }
        var possuiFuso = expirationDate.EndsWith('Z') ||
            System.Text.RegularExpressions.Regex.IsMatch(expirationDate, @"[+-]\d{2}:?\d{2}$");
        return possuiFuso &&
            DateTimeOffset.TryParse(expirationDate, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var instante) &&
            instante > agora;
    }
}
