using PVHSAUDE.Application.AppService;
using PVHSAUDE.Application.Interface;
namespace PVHSAUDE.Api.Services;

public class ImagemStorage(IWebHostEnvironment environment) : IImagemStorage
{
    private string Pasta => Path.Combine(environment.WebRootPath ?? Path.Combine(environment.ContentRootPath, "wwwroot"), "uploads", "credenciados");

    public async Task<string> SalvarCredenciadoAsync(Guid id, string extensao, Stream conteudo, CancellationToken ct)
    {
        // Validate a bounded copy before publishing any bytes.
        using var buffer = new MemoryStream();
        var bloco = new byte[81920];
        int lidos;
        while ((lidos = await conteudo.ReadAsync(bloco.AsMemory(), ct)) > 0)
        {
            if (buffer.Length + lidos > 5_242_880)
                throw new ServiceException(ServiceError.Invalid, "Imagem excede 5 MB.");
            await buffer.WriteAsync(bloco.AsMemory(0, lidos), ct);
        }
        var bytes = buffer.ToArray();
        var valida = extensao switch
        {
            ".jpg" or ".jpeg" => bytes.Length >= 4 && bytes[0] == 255 && bytes[1] == 216 && bytes[2] == 255 && bytes[^2] == 255 && bytes[^1] == 217,
            ".png" => bytes.Length >= 33 && bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) && bytes.AsSpan(12, 4).SequenceEqual("IHDR"u8),
            ".webp" => bytes.Length >= 20 && bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8) && bytes.AsSpan(8, 4).SequenceEqual("WEBP"u8),
            _ => false
        };
        if (!valida)
            throw new ServiceException(ServiceError.Invalid, "Conteúdo incompatível com o formato da imagem.");
        Directory.CreateDirectory(Pasta);
        var nome = $"{id:N}-{Guid.NewGuid():N}{extensao}";
        await using var destino = File.Create(Path.Combine(Pasta, nome));
        await destino.WriteAsync(bytes.AsMemory(), ct);
        return $"/uploads/credenciados/{nome}";
    }

    public Task ExcluirCredenciadoAsync(string url, CancellationToken ct)
    {
        const string prefixo = "/uploads/credenciados/";
        if (url.StartsWith(prefixo, StringComparison.Ordinal))
        {
            var nome = url[prefixo.Length..];
            if (nome.Length > 0 && nome is not ("." or "..") &&
                nome.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.'))
            {
                var pasta = Path.GetFullPath(Pasta);
                var arquivo = Path.GetFullPath(Path.Combine(pasta, nome));
                if (arquivo.StartsWith(pasta + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    File.Delete(arquivo);
            }
        }
        return Task.CompletedTask;
    }
}
