using System.Linq.Expressions;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Application.AppService;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;
using PVHSAUDE.Domain.Interfaces.Repository;
using PVHSAUDE.Infra.Helper.Settings;

internal static class RecuperacaoSenhaBeneficiarioTests
{
    public static async Task Run()
    {
        var usuarios = new Repo<Usuario>();
        var beneficiarios = new Repo<Beneficiario>();
        var recuperacoes = new Repo<RecuperacaoSenhaBeneficiario>();
        var verificacoes = new Repo<VerificacaoAcessoBeneficiario>();
        var clock = new Clock(new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero));
        var sender = new Sender();
        var logger = new Captura();
        var hasher = new PasswordHasher<Usuario>();
        var service = new RecuperacaoSenhaBeneficiarioService(
            usuarios, beneficiarios, recuperacoes, new Work(), sender, clock,
            Options.Create(new JwtSetting { SecretKey = new string('r', 64), Issuer = "tests", Audience = "tests" }),
            hasher, logger, verificacoes);
        var planoId = Guid.NewGuid();
        var titular = new Beneficiario("Ana", "12345678901", new DateTime(1990, 1, 1),
            planoId, DateTime.Today, DateTime.Today.AddYears(1));
        titular.Atualizar(titular.Nome, titular.Cpf, titular.DataNascimento, null,
            "ana@example.test", null, planoId, DateTime.Today, DateTime.Today.AddYears(1), StatusBeneficiario.Pendente);
        beneficiarios.Adicionar(titular);
        var conta = new Usuario { CpfSolicitado = titular.Cpf, Role = Role.Beneficiario, Ativo = true, BeneficiarioId = titular.Id };
        conta.SenhaHash = hasher.HashPassword(conta, "SenhaAntiga123!");
        usuarios.Adicionar(conta);

        await service.SolicitarAsync("98765432100", CancellationToken.None);
        Check(sender.Mensagens.Count == 0, "CPF inexistente não envia e-mail");
        await service.SolicitarAsync(titular.Cpf, CancellationToken.None);
        Check(sender.Mensagens.Count == 1 && sender.Mensagens[0].Email == "ana@example.test",
            "envia somente ao e-mail registrado");
        var codigo1 = sender.CodigoAtual;
        Check(recuperacoes.Items.Single().CodigoHash.Length == 64 &&
              recuperacoes.Items.Single().CodigoHash != codigo1, "código armazenado com hash");
        await service.SolicitarAsync(titular.Cpf, CancellationToken.None);
        Check(sender.Mensagens.Count == 1, "impede reenvio antes de dois minutos");

        for (var i = 0; i < 5; i++)
            await Invalid(() => service.RedefinirAsync(titular.Cpf, "999999", "SenhaNova123!", CancellationToken.None));
        Check(recuperacoes.Items.Single().Tentativas == 5, "limita tentativas de recuperação");
        await Invalid(() => service.RedefinirAsync(titular.Cpf, codigo1, "SenhaNova123!", CancellationToken.None));
        Check(hasher.VerifyHashedPassword(conta, conta.SenhaHash, "SenhaAntiga123!") != PasswordVerificationResult.Failed,
            "não altera senha após bloqueio de código");

        clock.Advance(TimeSpan.FromMinutes(2));
        await service.SolicitarAsync(titular.Cpf, CancellationToken.None);
        var codigo2 = sender.CodigoAtual;
        await Invalid(() => service.RedefinirAsync(titular.Cpf, codigo1, "SenhaNova123!", CancellationToken.None));
        var confirmacaoAntiga = new VerificacaoAcessoBeneficiario(conta.Id, titular.Id, "ana@example.test",
            new string('a', 64), clock.GetUtcNow().UtcDateTime, TimeSpan.FromMinutes(10));
        verificacoes.Adicionar(confirmacaoAntiga);
        var versaoAnterior = conta.VersaoCredencial;
        await service.RedefinirAsync(titular.Cpf, codigo2, "SenhaNova123!", CancellationToken.None);
        Check(hasher.VerifyHashedPassword(conta, conta.SenhaHash, "SenhaNova123!") != PasswordVerificationResult.Failed,
            "nova senha autentica");
        Check(hasher.VerifyHashedPassword(conta, conta.SenhaHash, "SenhaAntiga123!") == PasswordVerificationResult.Failed,
            "senha anterior deixa de autenticar");
        Check(conta.VersaoCredencial != versaoAnterior, "versão de credencial é rotacionada");
        Check(confirmacaoAntiga.ConsumidoEmUtc.HasValue && !confirmacaoAntiga.PodeValidar(clock.GetUtcNow().UtcDateTime),
            "recuperacao invalida codigos de confirmacao antigos");
        Check(recuperacoes.Items.Count(x => x.ConsumidoEmUtc.HasValue) == 1, "código é consumido uma única vez");
        await Invalid(() => service.RedefinirAsync(titular.Cpf, codigo2, "SenhaOutra123!", CancellationToken.None));
        Check(hasher.VerifyHashedPassword(conta, conta.SenhaHash, "SenhaNova123!") != PasswordVerificationResult.Failed,
            "código consumido não altera senha novamente");

        var outra = new Beneficiario("Bruna", "55544433322", DateTime.Today.AddYears(-30),
            planoId, DateTime.Today, DateTime.Today.AddYears(1));
        outra.Atualizar(outra.Nome, outra.Cpf, outra.DataNascimento, null,
            "bruna@example.test", null, planoId, DateTime.Today, DateTime.Today.AddYears(1), StatusBeneficiario.Pendente);
        beneficiarios.Adicionar(outra);
        var contaOutra = new Usuario { CpfSolicitado = outra.Cpf, Role = Role.Beneficiario, Ativo = true, BeneficiarioId = outra.Id };
        usuarios.Adicionar(contaOutra);
        await service.SolicitarAsync(outra.Cpf, CancellationToken.None);
        var expirado = sender.CodigoAtual;
        clock.Advance(TimeSpan.FromMinutes(11));
        await Invalid(() => service.RedefinirAsync(outra.Cpf, expirado, "SenhaNova123!", CancellationToken.None));
        Check(recuperacoes.Items.Last().ConsumidoEmUtc is null, "código expirado é rejeitado");
        sender.Falha = new System.IO.IOException("SMTP indisponivel senha-secreta codigo-123456 email@example.test");
        var total = sender.Mensagens.Count;
        await service.SolicitarAsync(outra.Cpf, CancellationToken.None);
        Check(sender.Mensagens.Count == total, "falha SMTP nao propaga erro nem envia mensagem");
        Check(logger.Registros.Any(x => x.Contains("IOException")) && logger.Registros.All(x => !x.Contains("senha-secreta") && !x.Contains("codigo-123456") && !x.Contains("email@example.test")), "log SMTP sem dados confidenciais");
        clock.Advance(TimeSpan.FromMinutes(2));
        sender.Falha = null;
        await service.SolicitarAsync(outra.Cpf, CancellationToken.None);
        Check(sender.Mensagens.Count == total + 1, "reenvio funciona apos restabelecimento SMTP");
        clock.Advance(TimeSpan.FromMinutes(2));
        using var cancelamento = new CancellationTokenSource();
        cancelamento.Cancel();
        sender.Falha = new OperationCanceledException(cancelamento.Token);
        var cancelado = false;
        try { await service.SolicitarAsync(outra.Cpf, cancelamento.Token); }
        catch (OperationCanceledException) { cancelado = true; }
        Check(cancelado, "cancelamento da requisicao SMTP propagado");
    }

    private static async Task Invalid(Func<Task> call)
    {
        try { await call(); throw new Exception("Código inválido foi aceito."); }
        catch (ServiceException ex) when (ex.Error == ServiceError.Validation) { }
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception("Recuperação beneficiário: " + message);
        Console.WriteLine("PASS: Recuperação beneficiário - " + message);
    }

    private sealed class Repo<T> : IEntityRepository<T> where T : class
    {
        public List<T> Items { get; } = [];
        public Task<List<T>> ListarAsync(Expression<Func<T, bool>>? filtro, CancellationToken ct,
            params Expression<Func<T, object>>[] includes) =>
            Task.FromResult((filtro is null ? Items : Items.Where(filtro.Compile())).ToList());
        public Task<T?> ObterAsync(Expression<Func<T, bool>> filtro, CancellationToken ct,
            params Expression<Func<T, object>>[] includes) =>
            Task.FromResult(Items.SingleOrDefault(filtro.Compile()));
        public Task<bool> ExisteAsync(Expression<Func<T, bool>> filtro, CancellationToken ct) =>
            Task.FromResult(Items.Any(filtro.Compile()));
        public void Adicionar(T entidade) => Items.Add(entidade);
        public void Remover(T entidade) => Items.Remove(entidade);
    }

    private sealed class Work : IUnitOfWork
    {
        public Task SalvarAsync(CancellationToken ct) => Task.CompletedTask;
        public Task<IRepositoryTransaction> BloquearUsuariosAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<IRepositoryTransaction> BloquearConfirmacaoAsync(string cpf, CancellationToken ct) =>
            Task.FromResult<IRepositoryTransaction>(new Transaction());

        private sealed class Transaction : IRepositoryTransaction
        {
            public Task CommitAsync(CancellationToken ct) => Task.CompletedTask;
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan time) => _now = _now.Add(time);
    }

    private sealed class Captura : Microsoft.Extensions.Logging.ILogger<RecuperacaoSenhaBeneficiarioService>
    {
        public List<string> Registros { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel level) => true;
        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel level, Microsoft.Extensions.Logging.EventId id, TState state, Exception? ex, Func<TState, Exception?, string> formatter) => Registros.Add(formatter(state, ex) + (ex?.ToString() ?? ""));
    }

    private sealed class Sender : IEmailSender
    {
        public Exception? Falha { get; set; }
        public List<(string Email, string Texto)> Mensagens { get; } = [];
        public string CodigoAtual => Regex.Match(Mensagens.Last().Texto, @"\b\d{6}\b").Value;
        public Task EnviarAsync(string destinatario, string assunto, string mensagem, string mensagemHtml, CancellationToken ct)
        {
            if (Falha is not null) throw Falha;
            Mensagens.Add((destinatario, mensagem));
            return Task.CompletedTask;
        }
    }
}
