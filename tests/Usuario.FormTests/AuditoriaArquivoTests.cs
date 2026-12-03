using Microsoft.Extensions.Logging;
using PVHSAUDE.Api.Services;

internal static class AuditoriaArquivoTests
{
    public static Task Run()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "pvh-auditoria-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(pasta);
        try
        {
            void Check(bool sucesso, string texto)
            {
                if (!sucesso) throw new Exception("AuditoriaArquivo: " + texto);
                Console.WriteLine("PASS: auditoria arquivo - " + texto);
            }
            var antigo = Path.Combine(pasta, $"auditoria-{DateTime.UtcNow.AddDays(-110):yyyy-MM-dd}.jsonl");
            var recente = Path.Combine(pasta, $"auditoria-{DateTime.UtcNow.AddDays(-10):yyyy-MM-dd}.jsonl");
            var outro = Path.Combine(pasta, "outro-arquivo.txt");
            File.WriteAllText(antigo, "antigo");
            File.WriteAllText(recente, "recente");
            File.WriteAllText(outro, "intocavel");
            using (var semRetencao = new AuditoriaArquivoLoggerProvider(pasta))
            {
                var logger = semRetencao.CreateLogger("testes");
                logger.LogInformation(new EventId(8100, "AuditoriaSeguranca"),
                    "Seguranca {Controlador}.{Acao} Status={Status} Ator={Ator} Alvo={Alvo} Trace={Trace} DuracaoMs={DuracaoMs}",
                    "Auth", "Login", 401, null, null, "teste", 1.25);
                Check(File.Exists(antigo), "retencao desativada preserva registros antigos");
            }
            using (var comRetencao = new AuditoriaArquivoLoggerProvider(pasta, 90))
            {
                var logger = comRetencao.CreateLogger("testes");
                logger.LogWarning(new EventId(8100, "AuditoriaSeguranca"),
                    "Seguranca {Controlador}.{Acao} Status={Status} Ator={Ator} Alvo={Alvo} Trace={Trace} DuracaoMs={DuracaoMs}",
                    "Auth", "Login", 429, null, null, "trace-limpo", 2.5);
                Check(!File.Exists(antigo), "retencao autorizada remove apenas registros expirados");
                Check(File.Exists(recente) && File.Exists(outro), "registros recentes e outros arquivos preservados");
                var atual = Path.Combine(pasta, $"auditoria-{DateTime.UtcNow:yyyy-MM-dd}.jsonl");
                var conteudo = File.ReadAllText(atual);
                Check(conteudo.Contains("\"Evento\":8100") && conteudo.Contains("\"Status\":\"429\""),
                    "logs estruturados gravados em JSONL");
                Check(!conteudo.Contains("senha=") && !conteudo.Contains("Bearer "), "nenhum segredo de requisicao registrado");
                logger.LogInformation(new EventId(1234), "Ignorar {Valor}", "segredo");
                Check(File.ReadAllText(atual) == conteudo, "outros eventos nao sao armazenados");
            }
            try
            {
                using var invalido = new AuditoriaArquivoLoggerProvider(pasta, 10);
                throw new Exception("Retencao de 10 dias indevidamente aceita.");
            }
            catch (ArgumentOutOfRangeException) { }
            Check(true, "politica impede retencao inferior a 30 dias");
            try
            {
                using var exagerada = new AuditoriaArquivoLoggerProvider(pasta, int.MaxValue);
                throw new Exception("Retencao excessiva indevidamente aceita.");
            }
            catch (ArgumentOutOfRangeException) { }
            Check(true, "politica rejeita retencao excessiva sem erro de data");
            var pastaFalha = Path.Combine(pasta, "falha");
            using var provedorFalha = new AuditoriaArquivoLoggerProvider(pastaFalha);
            Directory.CreateDirectory(Path.Combine(pastaFalha, $"auditoria-{DateTime.UtcNow:yyyy-MM-dd}.jsonl"));
            var erroAnterior = Console.Error;
            using var avisos = new StringWriter();
            try
            {
                Console.SetError(avisos);
                var logger = provedorFalha.CreateLogger("testes");
                for (var i = 0; i < 3; i++)
                    logger.LogWarning(new EventId(8100),
                        "Seguranca {Controlador}.{Acao} Status={Status} Ator={Ator} Alvo={Alvo} Trace={Trace} DuracaoMs={DuracaoMs}",
                        "Auth", "Login", 401, null, null, "teste", 1.0);
            }
            finally { Console.SetError(erroAnterior); }
            Check(avisos.ToString().Split("falha de armazenamento").Length == 2,
                "falhas repetidas de armazenamento geram somente um aviso");
            // Os links sao criados apenas na pasta temporaria do teste, nunca em diretorios reais.
            var pastaLink = Path.Combine(pasta, "link-arquivo");
            Directory.CreateDirectory(pastaLink);
            var alvoExterno = Path.Combine(pasta, "alvo-preservado.txt");
            File.WriteAllText(alvoExterno, "preservar");
            var linkDiario = Path.Combine(pastaLink, $"auditoria-{DateTime.UtcNow:yyyy-MM-dd}.jsonl");
            try
            {
                File.CreateSymbolicLink(linkDiario, alvoExterno);
                using var provedorLink = new AuditoriaArquivoLoggerProvider(pastaLink);
                var loggerLink = provedorLink.CreateLogger("testes");
                loggerLink.LogInformation(new EventId(8100),
                    "Seguranca {Controlador}.{Acao} Status={Status} Ator={Ator} Alvo={Alvo} Trace={Trace} DuracaoMs={DuracaoMs}",
                    "Auth", "Login", 401, null, null, "teste", 1.0);
                Check(File.ReadAllText(alvoExterno) == "preservar", "link simbolico nao permite redirecionar escrita do log");
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
            {
                Console.WriteLine("SKIP: auditoria arquivo - ambiente nao permite criar link simbolico: " + ex.GetType().Name);
            }
        }
        finally
        {
            Directory.Delete(pasta, recursive: true);
        }
        return Task.CompletedTask;
    }
}
