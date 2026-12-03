using System.Linq.Expressions;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging.Abstractions;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Application.AppService;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;
using PVHSAUDE.Domain.Interfaces.Repository;
using PVHSAUDE.Infra.Helper.Settings;

internal static class ConfirmacaoBeneficiarioTests
{
    public static async Task Run()
    {
        var usuarios = new Repo<Usuario>();
        var beneficiarios = new Repo<Beneficiario>();
        var verificacoes = new Repo<VerificacaoAcessoBeneficiario>();
        var clock = new Clock(new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero));
        var sender = new Sender();
        var logger = new Captura();
        var service = new ConfirmacaoAcessoBeneficiario(usuarios, beneficiarios, verificacoes,
            new Work(), sender, clock, Options.Create(new JwtSetting
            {
                SecretKey = new string('s', 64), Issuer = "tests", Audience = "tests"
            }), logger, new PasswordHasher<Usuario>());
        var planoId = Guid.NewGuid();
        var titular = new Beneficiario("Ana", "12345678901", new DateTime(1990, 1, 1), planoId,
            DateTime.Today, DateTime.Today.AddYears(1));
        titular.Atualizar("Ana", titular.Cpf, titular.DataNascimento, null, "ana@example.test", null,
            planoId, DateTime.Today, DateTime.Today.AddYears(1), StatusBeneficiario.Pendente);
        var dependente = new Dependente(titular.Id, "Bruno", "55544433322", new DateTime(2010, 1, 1), GrauParentesco.Filho);
        titular.Dependentes.Add(dependente);
        beneficiarios.Adicionar(titular);
        var conta = new Usuario { CpfSolicitado = titular.Cpf, Role = Role.Beneficiario, Ativo = false };
        var contaDep = new Usuario { CpfSolicitado = dependente.Cpf, Role = Role.Beneficiario, Ativo = false };
        usuarios.Adicionar(conta);
        usuarios.Adicionar(contaDep);

        await service.SolicitarAsync("99988877766", CancellationToken.None);
        Check(sender.Mensagens.Count == 0, "CPF inexistente não dispara mensagem");
        await service.SolicitarAsync(titular.Cpf, CancellationToken.None);
        Check(sender.Mensagens.Count == 1 && sender.Mensagens[0].Email == "ana@example.test",
            "código enviado somente ao endereço registrado do titular");
        var primeiro = sender.CodigoAtual;
        Check(!conta.Ativo && conta.BeneficiarioId is null, "envio não ativa a conta");
        Check(verificacoes.Items.Single().CodigoHash != primeiro && verificacoes.Items.Single().CodigoHash.Length == 64,
            "código não é armazenado em texto puro");
        await service.SolicitarAsync(titular.Cpf, CancellationToken.None);
        Check(sender.Mensagens.Count == 1, "reenvio bloqueado durante intervalo mínimo");

        for (var i = 0; i < 5; i++)
            await Invalid(() => service.ConfirmarAsync(titular.Cpf, "999999", "NovaSenha!123", CancellationToken.None));
        Check(verificacoes.Items.Single().Tentativas == 5, "cinco tentativas incorretas são persistidas");
        await Invalid(() => service.ConfirmarAsync(titular.Cpf, primeiro, "NovaSenha!123", CancellationToken.None));
        Check(!conta.Ativo, "código bloqueado não pode ser reutilizado após cinco erros");

        clock.Advance(TimeSpan.FromMinutes(2));
        await service.SolicitarAsync(titular.Cpf, CancellationToken.None);
        Check(sender.Mensagens.Count == 2, "novo código pode ser solicitado após intervalo");
        var segundo = sender.CodigoAtual;
        await Invalid(() => service.ConfirmarAsync(titular.Cpf, primeiro, "NovaSenha!123", CancellationToken.None));
        Check(!conta.Ativo, "código anterior não confirma uma solicitação posterior");
        await service.ConfirmarAsync(titular.Cpf, segundo, "NovaSenha!123", CancellationToken.None);
        Check(conta.Ativo && conta.BeneficiarioId == titular.Id && verificacoes.Items.Count(x => x.ConsumidoEmUtc.HasValue) == 1,
            "código correto vincula e ativa uma única vez");
        await Invalid(() => service.ConfirmarAsync(titular.Cpf, segundo, "NovaSenha!123", CancellationToken.None));
        Check(sender.Mensagens.Count == 2, "reutilização do código não reenvia mensagem");

        await service.SolicitarAsync(dependente.Cpf, CancellationToken.None);
        Check(sender.Mensagens.Count == 2 && !contaDep.Ativo,
            "dependente sem e-mail próprio permanece pendente");
        dependente.Atualizar(dependente.Nome, dependente.Cpf, dependente.DataNascimento, dependente.GrauParentesco, "bruno@example.test");
        await service.SolicitarAsync(dependente.Cpf, CancellationToken.None);
        Check(sender.Mensagens.Count == 3 && sender.Mensagens.Last().Email == "bruno@example.test",
            "dependente recebe somente no seu próprio e-mail");
        var codigoDep = sender.CodigoAtual;
        dependente.Atualizar(dependente.Nome, dependente.Cpf, dependente.DataNascimento, dependente.GrauParentesco, "novo@example.test");
        await Invalid(() => service.ConfirmarAsync(dependente.Cpf, codigoDep, "NovaSenha!123", CancellationToken.None));
        Check(!contaDep.Ativo, "mudança de e-mail invalida confirmação anterior");
        clock.Advance(TimeSpan.FromMinutes(2));
        await service.SolicitarAsync(dependente.Cpf, CancellationToken.None);
        Check(sender.Mensagens.Last().Email == "novo@example.test", "novo código usa e-mail atualizado");
        await service.ConfirmarAsync(dependente.Cpf, sender.CodigoAtual, "NovaSenha!123", CancellationToken.None);
        Check(contaDep.Ativo && contaDep.BeneficiarioId == titular.Id,
            "dependente confirma sem receber dados do titular");

        var outro = new Beneficiario("Outra", "98765432100", DateTime.Today.AddYears(-30), planoId, DateTime.Today, DateTime.Today.AddYears(1));
        outro.Atualizar(outro.Nome, outro.Cpf, outro.DataNascimento, null, "outra@example.test", null,
            planoId, DateTime.Today, DateTime.Today.AddYears(1), StatusBeneficiario.Pendente);
        beneficiarios.Adicionar(outro);
        var contaOutra = new Usuario { CpfSolicitado = outro.Cpf, Role = Role.Beneficiario, Ativo = false };
        usuarios.Adicionar(contaOutra);
        await service.SolicitarAsync(outro.Cpf, CancellationToken.None);
        var expirado = sender.CodigoAtual;
        clock.Advance(TimeSpan.FromMinutes(11));
        await Invalid(() => service.ConfirmarAsync(outro.Cpf, expirado, "NovaSenha!123", CancellationToken.None));
        Check(!contaOutra.Ativo, "código expirado não ativa a conta");
        sender.Falha = new System.IO.IOException("SMTP indisponivel senha-secreta codigo-123456 email@example.test");
        var total = sender.Mensagens.Count;
        await service.SolicitarAsync(outro.Cpf, CancellationToken.None);
        Check(sender.Mensagens.Count == total && !contaOutra.Ativo, "falha SMTP nao propaga erro nem ativa conta");
        Check(logger.Registros.Any(x => x.Contains("IOException")) && logger.Registros.All(x => !x.Contains("senha-secreta") && !x.Contains("codigo-123456") && !x.Contains("email@example.test")), "log SMTP sem dados confidenciais");
        clock.Advance(TimeSpan.FromMinutes(2));
        sender.Falha = null;
        await service.SolicitarAsync(outro.Cpf, CancellationToken.None);
        Check(sender.Mensagens.Count == total + 1, "reenvio apos restabelecimento SMTP");
        clock.Advance(TimeSpan.FromMinutes(2));
        using var cancelamento = new CancellationTokenSource();
        cancelamento.Cancel();
        sender.Falha = new OperationCanceledException(cancelamento.Token);
        var cancelado = false;
        try { await service.SolicitarAsync(outro.Cpf, cancelamento.Token); }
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
        if (!ok) throw new Exception("Confirmação beneficiário: " + message);
        Console.WriteLine("PASS: Confirmação beneficiário - " + message);
    }

    private sealed class Repo<T> : IEntityRepository<T> where T : class
    {
        public List<T> Items { get; } = [];
        public Task<List<T>> ListarAsync(Expression<Func<T, bool>>? filtro, CancellationToken ct, params Expression<Func<T, object>>[] includes) =>
            Task.FromResult((filtro is null ? Items : Items.Where(filtro.Compile())).ToList());
        public Task<T?> ObterAsync(Expression<Func<T, bool>> filtro, CancellationToken ct, params Expression<Func<T, object>>[] includes) =>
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
        public void Advance(TimeSpan span) => _now = _now.Add(span);
    }

    private sealed class Captura : Microsoft.Extensions.Logging.ILogger<ConfirmacaoAcessoBeneficiario>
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
