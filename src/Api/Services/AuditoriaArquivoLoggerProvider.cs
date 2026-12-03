using System.Text;
using Microsoft.Extensions.Logging;

namespace PVHSAUDE.Api.Services;

/// <summary>Armazena somente eventos estruturados da auditoria 8100 em arquivos diários.</summary>
public sealed class AuditoriaArquivoLoggerProvider : ILoggerProvider
{
    private readonly string diretorio;
    private readonly int retencaoDias;
    private readonly object sincronizacao = new();
    private DateOnly ultimaLimpeza = DateOnly.MinValue;
    private DateTime ultimoAvisoFalha = DateTime.MinValue;

    // Retencao desligada por padrao: ativar somente apos aprovacao da politica institucional.
    public AuditoriaArquivoLoggerProvider(string diretorio, int retencaoDias = 0)
    {
        if (retencaoDias < 0 || retencaoDias is > 0 and < 30 || retencaoDias > 36500)
            throw new ArgumentOutOfRangeException(nameof(retencaoDias), "A retencao deve ser zero (desativada) ou entre 30 e 36500 dias.");
        this.diretorio = Path.GetFullPath(diretorio);
        this.retencaoDias = retencaoDias;
        Directory.CreateDirectory(this.diretorio);
    }

    private void LimparExpirados(DateTime utcAgora)
    {
        if (retencaoDias == 0) return;
        var hoje = DateOnly.FromDateTime(utcAgora);
        if (ultimaLimpeza == hoje) return;
        ultimaLimpeza = hoje;
        var corte = hoje.AddDays(-retencaoDias);
        try
        {
            foreach (var caminho in Directory.EnumerateFiles(diretorio, "auditoria-*.jsonl", SearchOption.TopDirectoryOnly))
            {
                var nome = Path.GetFileName(caminho);
                if (nome.Length != 26 || !nome.StartsWith("auditoria-", StringComparison.Ordinal) ||
                    !nome.EndsWith(".jsonl", StringComparison.Ordinal) ||
                    !DateOnly.TryParseExact(nome.Substring(10, 10), "yyyy-MM-dd",
                        System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.None, out var data) || data >= corte)
                    continue;
                try
                {
                    if ((File.GetAttributes(caminho) & FileAttributes.ReparsePoint) != 0) continue;
                    File.Delete(caminho);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                { Console.Error.WriteLine($"Auditoria 8100: falha ao expirar arquivo ({ex.GetType().Name})."); }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { Console.Error.WriteLine($"Auditoria 8100: falha de retencao ({ex.GetType().Name})."); }
    }

    public ILogger CreateLogger(string categoryName) => new AuditoriaArquivoLogger(this);
    public void Dispose() { }

    private sealed class AuditoriaArquivoLogger(AuditoriaArquivoLoggerProvider owner) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
            Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (eventId.Id != 8100 || !IsEnabled(logLevel)) return;
            // O middleware fornece exclusivamente controlador, ação, status, IDs, trace e duração.
            var campos = state as IEnumerable<KeyValuePair<string, object?>>;
            if (campos is null) return;
            var permitidos = new HashSet<string>(StringComparer.Ordinal)
                { "Controlador", "Acao", "Status", "Ator", "Alvo", "Trace", "DuracaoMs" };
            var valores = campos.Where(c => permitidos.Contains(c.Key))
                .ToDictionary(c => c.Key, c => c.Value?.ToString(), StringComparer.Ordinal);
            if (valores.Count != permitidos.Count) return;
            var registro = System.Text.Json.JsonSerializer.Serialize(new
            {
                HorarioUtc = DateTimeOffset.UtcNow,
                Evento = eventId.Id,
                Nivel = logLevel.ToString(),
                Controlador = valores["Controlador"],
                Acao = valores["Acao"],
                Status = valores["Status"],
                Ator = valores["Ator"],
                Alvo = valores["Alvo"],
                Trace = valores["Trace"],
                DuracaoMs = valores["DuracaoMs"]
            });
            lock (owner.sincronizacao)
            {
                var agora = DateTime.UtcNow;
                var arquivo = Path.Combine(owner.diretorio, $"auditoria-{agora:yyyy-MM-dd}.jsonl");
                try
                {
                    if ((File.GetAttributes(owner.diretorio) & FileAttributes.ReparsePoint) != 0 ||
                        (File.Exists(arquivo) && (File.GetAttributes(arquivo) & FileAttributes.ReparsePoint) != 0))
                        throw new IOException("Destino de auditoria nao permitido.");
                    owner.LimparExpirados(agora);
                    File.AppendAllText(arquivo, registro + Environment.NewLine, Encoding.UTF8);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    if (agora - owner.ultimoAvisoFalha >= TimeSpan.FromMinutes(1))
                    {
                        owner.ultimoAvisoFalha = agora;
                        Console.Error.WriteLine($"Auditoria 8100: falha de armazenamento ({ex.GetType().Name}).");
                    }
                }
            }
        }
    }
}
