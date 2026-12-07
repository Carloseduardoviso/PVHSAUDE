using System.Linq.Expressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using PVHSAUDE.Api.Services;
using PVHSAUDE.Application.AppService;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;
using PVHSAUDE.Domain.Interfaces.Repository;

internal static class AlteracaoSenhaBeneficiarioTests
{
    public static async Task Run()
    {
        var usuarios = new Repo<Usuario>();
        var recuperacoes = new Repo<RecuperacaoSenhaBeneficiario>();
        var verificacoes = new Repo<VerificacaoAcessoBeneficiario>();
        var hasher = new PasswordHasher<Usuario>();
        var clock = TimeProvider.System;
        var work = new Work();
        var service = new AlteracaoSenhaBeneficiarioService(usuarios, recuperacoes, work, hasher, clock,
            NullLogger<AlteracaoSenhaBeneficiarioService>.Instance, verificacoes);
        var conta = new Usuario { Role = Role.Beneficiario, Ativo = true, CpfSolicitado = "12345678901", BeneficiarioId = Guid.NewGuid() };
        conta.SenhaHash = hasher.HashPassword(conta, "SenhaAntiga123!");
        usuarios.Adicionar(conta);
        var outraConta = new Usuario { Role = Role.Beneficiario, Ativo = true, CpfSolicitado = "98765432100", BeneficiarioId = Guid.NewGuid() };
        outraConta.SenhaHash = hasher.HashPassword(outraConta, "SenhaOutra123!");
        usuarios.Adicionar(outraConta);
        var desafio = new RecuperacaoSenhaBeneficiario(conta.Id, conta.BeneficiarioId.Value,
            "ana@example.test", new string('a', 64), DateTime.UtcNow, TimeSpan.FromMinutes(10));
        recuperacoes.Adicionar(desafio);
        var confirmacao = new VerificacaoAcessoBeneficiario(conta.Id, conta.BeneficiarioId.Value,
            "ana@example.test", new string('b', 64), DateTime.UtcNow, TimeSpan.FromMinutes(10));
        verificacoes.Adicionar(confirmacao);
        var versao = conta.VersaoCredencial;

        await Invalid(() => service.AlterarAsync(Guid.NewGuid(), "SenhaAntiga123!", "NovaSenha123!", CancellationToken.None),
            ServiceError.Unauthorized);
        Check(conta.VersaoCredencial == versao, "ID de outra conta não altera senha");

        await Invalid(() => service.AlterarAsync(conta.Id, "SenhaErrada", "NovaSenha123!", CancellationToken.None),
            ServiceError.Validation);
        Check(conta.VersaoCredencial == versao, "senha atual incorreta é rejeitada");

        await Invalid(() => service.AlterarAsync(conta.Id, "SenhaAntiga123!", "SenhaAntiga123!", CancellationToken.None),
            ServiceError.Validation);
        Check(conta.VersaoCredencial == versao, "não reutiliza a mesma senha");

        await Invalid(() => service.AlterarAsync(conta.Id, "SenhaAntiga123!", "curta", CancellationToken.None),
            ServiceError.Validation);
        Check(conta.VersaoCredencial == versao, "nova senha curta é rejeitada");

        var inativa = new Usuario { Role = Role.Beneficiario, Ativo = false, CpfSolicitado = "55555555555", BeneficiarioId = Guid.NewGuid() };
        inativa.SenhaHash = hasher.HashPassword(inativa, "SenhaAntiga123!");
        usuarios.Adicionar(inativa);
        await Invalid(() => service.AlterarAsync(inativa.Id, "SenhaAntiga123!", "NovaSenha123!", CancellationToken.None),
            ServiceError.Unauthorized);
        Check(!inativa.Ativo, "conta inativa não altera senha");

        var admin = new Usuario { Role = Role.Administrador, Ativo = true, CpfSolicitado = "22222222222", BeneficiarioId = Guid.NewGuid() };
        admin.SenhaHash = hasher.HashPassword(admin, "SenhaAntiga123!");
        usuarios.Adicionar(admin);
        await Invalid(() => service.AlterarAsync(admin.Id, "SenhaAntiga123!", "NovaSenha123!", CancellationToken.None),
            ServiceError.Unauthorized);
        Check(admin.VersaoCredencial != Guid.Empty, "usuário administrativo não usa o serviço de beneficiário");

        await service.AlterarAsync(conta.Id, "SenhaAntiga123!", "NovaSenha123!", CancellationToken.None);
        Check(hasher.VerifyHashedPassword(conta, conta.SenhaHash, "NovaSenha123!") != PasswordVerificationResult.Failed,
            "nova senha passa na validação");
        Check(hasher.VerifyHashedPassword(conta, conta.SenhaHash, "SenhaAntiga123!") == PasswordVerificationResult.Failed,
            "senha antiga deixa de autenticar");
        Check(conta.VersaoCredencial != versao, "versão de credencial rotacionada invalida tokens antigos");
        Check(desafio.ConsumidoEmUtc.HasValue, "códigos de recuperação pendentes são consumidos");
        Check(confirmacao.ConsumidoEmUtc.HasValue && !confirmacao.PodeValidar(DateTime.UtcNow),
            "códigos de confirmação pendentes são consumidos ao alterar senha");
        Check(hasher.VerifyHashedPassword(outraConta, outraConta.SenhaHash, "SenhaOutra123!") != PasswordVerificationResult.Failed,
            "senha de outra conta não foi alterada");
        Check(work.Commits == 1, "alteração confirmada em transação");

        await Invalid(() => service.AlterarAsync(conta.Id, "SenhaAntiga123!", "TerceiraSenha123!", CancellationToken.None),
            ServiceError.Validation);
        Check(hasher.VerifyHashedPassword(conta, conta.SenhaHash, "NovaSenha123!") != PasswordVerificationResult.Failed,
            "senha antiga não pode alterar novamente");
    }

    private static async Task Invalid(Func<Task> action, ServiceError expected)
    {
        try { await action(); throw new Exception("Operação indevida foi aceita."); }
        catch (ServiceException ex) when (ex.Error == expected) { }
    }

    private static void Check(bool condition, string label)
    {
        if (!condition) throw new Exception("Alteração beneficiário: " + label);
        Console.WriteLine("PASS: Alteração beneficiário - " + label);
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
        public int Commits { get; private set; }
        public Task SalvarAsync(CancellationToken ct) => Task.CompletedTask;
        public Task<IRepositoryTransaction> BloquearUsuariosAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<IRepositoryTransaction> BloquearConfirmacaoAsync(string cpf, CancellationToken ct) =>
            Task.FromResult<IRepositoryTransaction>(new Transaction(this));
        private sealed class Transaction(Work work) : IRepositoryTransaction
        {
            public Task CommitAsync(CancellationToken ct) { work.Commits++; return Task.CompletedTask; }
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
