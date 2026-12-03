using System.Linq.Expressions;
using AutoMapper;
using AutoMapper.Extensions.ExpressionMapping;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PVHSAUDE.Application.AppService;
using PVHSAUDE.Application.AutoMapper;
using PVHSAUDE.Application.ViewModels;
using PVHSAUDE.Api.Controllers;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;
using PVHSAUDE.Domain.Interfaces.Repository;
using PVHSAUDE.Infra.Auth.Interface;
using PVHSAUDE.Infra.Helper.Settings;

internal static class AreaBeneficiarioTests
{
    public static async Task Run()
    {
        var usuarios = new MemoryRepository<Usuario>();
        var beneficiarios = new MemoryRepository<Beneficiario>();
        var planos = new MemoryRepository<Plano>();
        var hasher = new PasswordHasher<Usuario>();
        var recuperacoes = new MemoryRepository<RecuperacaoSenhaBeneficiario>();
        var service = new PortalAcessoService(usuarios, beneficiarios, planos, new MemoryWork(), hasher, recuperacoes);
        var plano = new Plano("Família", null, 49.90m, Periodicidade.Mensal, null);
        var intencao = new IntencaoVenda("Ana Silva", "ana@example.com", "69999999999", "12345678901",
            plano.Id, plano.Nome, 49.90m, 2, "Endereço", "Bruno; Maria");
        Check(intencao.ValorTotal == 73.70m, "solicitação calcula R$ 11,90 por dependente");
        planos.Adicionar(plano);
        var titular = new Beneficiario("Ana Silva", "12345678901", new DateTime(1990, 1, 1), plano.Id, DateTime.Today, DateTime.Today.AddYears(1));
        titular.Dependentes.Add(new Dependente(titular.Id, "Bruno Silva", "55544433322", new DateTime(2012, 2, 2), GrauParentesco.Filho));
        beneficiarios.Adicionar(titular);

        try
        {
            await service.RegistrarAsync(new CadastroAcessoBeneficiarioVm
            {
                Cpf = "99988877766", Senha = "senha-segura-123"
            }, CancellationToken.None);
            throw new Exception("CPF sem carteirinha criou conta.");
        }
        catch (ServiceException ex) when (ex.Error == ServiceError.Validation && ex.Message.Contains("Peça sua carteirinha")) { }
        Check(usuarios.Items.Count == 0, "CPF sem carteirinha não cria conta e recebe orientação");

        await service.RegistrarAsync(new CadastroAcessoBeneficiarioVm
        {
            Cpf = "123.456.789-01", Senha = "senha-segura-123"
        }, CancellationToken.None);
        var conta = usuarios.Items.Single();
        Check(conta.Role == Role.Beneficiario && !conta.Ativo && conta.BeneficiarioId is null && conta.CpfSolicitado == titular.Cpf,
            "cadastro solicita acesso sem ativar conta ou vincular beneficiário");
        Check((await service.ListarPendentesAsync(CancellationToken.None)).Any(x => x.UsuarioId == conta.Id),
            "solicitação de titular fica pendente para verificação administrativa");
        try
        {
            await service.MinhaAreaAsync(conta.Id, CancellationToken.None);
            throw new Exception("Conta pendente acessou a área privada.");
        }
        catch (ServiceException ex) when (ex.Error == ServiceError.Unauthorized) { }
        try
        {
            await service.AprovarAsync(conta.Id, titular.Id, CancellationToken.None);
            throw new Exception("Aprovação antiga liberou conta sem emissão de credencial.");
        }
        catch (ServiceException ex) when (ex.Error == ServiceError.Validation) { }
        var credencialTitular = await service.EmitirAcessoAsync(titular.Cpf, CancellationToken.None);
        Check(conta.Ativo && conta.BeneficiarioId == titular.Id,
            "emissão administrativa vincula e ativa titular após conferência de identidade");
        Check(conta.NomeCompleto == titular.Nome && conta.Email.StartsWith("acesso-") && conta.Email.EndsWith("@pvh.local"),
            "nome vem do cadastro administrativo e e-mail interno não é solicitado ao cliente");
        Check(hasher.VerifyHashedPassword(conta, conta.SenhaHash, "senha-segura-123") == PasswordVerificationResult.Failed &&
              hasher.VerifyHashedPassword(conta, conta.SenhaHash, credencialTitular.SenhaTemporaria) != PasswordVerificationResult.Failed,
            "senha escolhida no cadastro pendente é substituída por credencial administrativa");
        var versaoAntesBloqueio = conta.VersaoCredencial;
        var codigoPendente = new RecuperacaoSenhaBeneficiario(conta.Id, titular.Id, "ana@example.com",
            "hash-ficticio", DateTime.UtcNow, TimeSpan.FromMinutes(10));
        recuperacoes.Adicionar(codigoPendente);
        await service.DefinirBloqueioAsync(conta.Id, true, CancellationToken.None);
        Check(codigoPendente.ConsumidoEmUtc is not null && !codigoPendente.PodeValidar(DateTime.UtcNow),
            "bloqueio administrativo invalida codigos de recuperacao pendentes");
        try
        {
            await service.EmitirAcessoAsync(titular.Cpf, CancellationToken.None);
            throw new Exception("Emissao administrativa reativou conta bloqueada.");
        }
        catch (ServiceException ex) when (ex.Error == ServiceError.Conflict) { }
        Check(!conta.Ativo && conta.VersaoCredencial != versaoAntesBloqueio,
            "emissao de credenciais nao contorna bloqueio administrativo");
        Check(!conta.Ativo && conta.VersaoCredencial != versaoAntesBloqueio, "bloqueio revoga versao de credencial");
        var versaoBloqueada = conta.VersaoCredencial;
        await service.DefinirBloqueioAsync(conta.Id, true, CancellationToken.None);
        Check(conta.VersaoCredencial == versaoBloqueada, "bloqueio repetido nao reativa nem gira credencial");
        try { await service.MinhaAreaAsync(conta.Id, CancellationToken.None); throw new Exception("Conta bloqueada acessou area."); }
        catch (ServiceException ex) when (ex.Error == ServiceError.Unauthorized) { }
        Check(true, "conta bloqueada nao acessa area privada");
        await service.DefinirBloqueioAsync(conta.Id, false, CancellationToken.None);
        Check(conta.Ativo && conta.VersaoCredencial != versaoBloqueada && conta.VersaoCredencial != versaoAntesBloqueio,
            "reativacao nao recupera tokens anteriores");
        var codigoReemissao = new RecuperacaoSenhaBeneficiario(conta.Id, titular.Id, "ana@example.com",
            "hash-reemissao", DateTime.UtcNow, TimeSpan.FromMinutes(10));
        recuperacoes.Adicionar(codigoReemissao);
        var versaoAntesReemissao = conta.VersaoCredencial;
        var novaCredencial = await service.EmitirAcessoAsync(titular.Cpf, CancellationToken.None);
        Check(codigoReemissao.ConsumidoEmUtc is not null && !codigoReemissao.PodeValidar(DateTime.UtcNow),
            "reemissao administrativa invalida codigos de recuperacao pendentes");
        Check(conta.VersaoCredencial != versaoAntesReemissao &&
              hasher.VerifyHashedPassword(conta, conta.SenhaHash, novaCredencial.SenhaTemporaria) != PasswordVerificationResult.Failed,
            "reemissao rotaciona credencial e aplica nova senha");
        credencialTitular = novaCredencial;
        var versaoReativada = conta.VersaoCredencial;
        await service.DefinirBloqueioAsync(conta.Id, false, CancellationToken.None);
        Check(conta.VersaoCredencial == versaoReativada, "reativacao repetida nao altera credencial");
        Check((await service.ListarContasAsync(CancellationToken.None)).Any(x => x.UsuarioId == conta.Id && x.Ativo),
            "painel administrativo lista conta reativada");        var area = await service.MinhaAreaAsync(conta.Id, CancellationToken.None);
        Check(area.Nome == "Ana Silva" && area.PlanoNome == "Família" && area.Dependentes.Count == 1,
            "titular acessa seus dados, plano e dependentes");
        Check(!area.EhDependente, "carteirinha do titular recebe identificação correta");
        Check(area.PlanoValor == 49.90m, "titular consulta o valor do próprio plano");

        await service.RegistrarAsync(new CadastroAcessoBeneficiarioVm
        {
            Cpf = "555.444.333-22", Senha = "senha-segura-456"
        }, CancellationToken.None);
        var contaDependente = usuarios.Items.Single(x => x.CpfSolicitado == "55544433322");
        Check(!contaDependente.Ativo && contaDependente.BeneficiarioId is null,
            "dependente também permanece pendente de verificação");
        try
        {
            await service.MinhaAreaAsync(contaDependente.Id, CancellationToken.None);
            throw new Exception("Dependente pendente acessou a área privada.");
        }
        catch (ServiceException ex) when (ex.Error == ServiceError.Unauthorized) { }
        var credencialDependente = await service.EmitirAcessoAsync(contaDependente.CpfSolicitado!, CancellationToken.None);
        var areaDependente = await service.MinhaAreaAsync(contaDependente.Id, CancellationToken.None);
        Check(contaDependente.BeneficiarioId == titular.Id && areaDependente.Nome == "Bruno Silva" && areaDependente.Cpf == "55544433322",
            "CPF do dependente também cria acesso ao plano da família");
        Check(areaDependente.Dependentes.Count == 0 && areaDependente.Email is null && areaDependente.Endereco is null,
            "dependente não recebe dados pessoais dos outros membros");
        Check(areaDependente.EhDependente, "carteirinha do dependente recebe identificação correta");
        Check(areaDependente.PlanoValor is null && areaDependente.GrauParentesco == GrauParentesco.Filho,
            "dependente recebe parentesco sem o preço do plano do titular");
        Check(areaDependente.ValorDependente == 11.90m,
            "dependente consulta o valor mostrado no cadastro administrativo");

        try
        {
            await service.RegistrarAsync(new CadastroAcessoBeneficiarioVm
            {
                Cpf = titular.Cpf, Senha = "senha-segura-789"
            }, CancellationToken.None);
            throw new Exception("CPF com conta existente criou duplicata.");
        }
        catch (ServiceException ex) when (ex.Error == ServiceError.Conflict) { }
        Check(usuarios.Items.Count == 2, "CPF já vinculado não cria outra conta");

        var mapper = new MapperConfiguration(c => { c.AddExpressionMapping(); c.AddProfile<AutoMapperConfig>(); }, NullLoggerFactory.Instance).CreateMapper();
        var jwt = new AppJwtService(Options.Create(new JwtSetting { SecretKey = new string('x', 64), Issuer = "tests", Audience = "tests" }));
        var auth = new AuthService(usuarios, beneficiarios, new MemoryWork(), mapper, hasher, jwt);
        var entradaTitular = await auth.LoginCpfAsync(new LoginCpfBeneficiarioVm { Cpf = "123.456.789-01", Senha = credencialTitular.SenhaTemporaria }, CancellationToken.None);
        var entradaDependente = await auth.LoginCpfAsync(new LoginCpfBeneficiarioVm { Cpf = "55544433322", Senha = credencialDependente.SenhaTemporaria }, CancellationToken.None);
        Check(entradaTitular.Usuario.UsuarioId == conta.Id && entradaDependente.Usuario.UsuarioId == contaDependente.Id,
            "login com CPF e senha identifica titular e dependente separadamente");
        foreach (var credencial in new[] { (conta, credencialTitular.SenhaTemporaria), (contaDependente, credencialDependente.SenhaTemporaria) })
        {
            try
            {
                await auth.LoginAsync(new LoginVm { Email = credencial.Item1.Email, Senha = credencial.Item2 }, CancellationToken.None);
                throw new Exception("Beneficiario autenticado pelo login administrativo.");
            }
            catch (ServiceException ex) when (ex.Error == ServiceError.Unauthorized) { }
        }
        Check(true, "beneficiarios nao autenticam pelo endpoint de email administrativo");
        try
        {
            await auth.LoginCpfAsync(new LoginCpfBeneficiarioVm { Cpf = titular.Cpf, Senha = "senha-errada" }, CancellationToken.None);
            throw new Exception("Senha incorreta deu acesso.");
        }
        catch (ServiceException ex) when (ex.Error == ServiceError.Unauthorized) { }
        Check(true, "senha incorreta não dá acesso");

        beneficiarios.Adicionar(new Beneficiario("Sem Conta", "98765432100", new DateTime(1994, 1, 1), plano.Id, DateTime.Today, DateTime.Today.AddYears(1)));
        var cadastroEndpoint = new AcessoBeneficiarioController(service);
        foreach (var cpfTeste in new[] { "99988877766", titular.Cpf, "98765432100" })
        {
            Check(await cadastroEndpoint.Cadastro(new CadastroAcessoBeneficiarioVm { Cpf = cpfTeste, Senha = "senha-segura-123" }, CancellationToken.None) is AcceptedResult,
                "cadastro público retorna 202 independentemente da existência de conta ou carteirinha");
        }
        var endpoint = new AuthController(auth);
        Check(await endpoint.LoginBeneficiario(new LoginCpfBeneficiarioVm { Cpf = "98765432100", Senha = "qualquer-senha" }, CancellationToken.None) is UnauthorizedResult,
            "CPF sem conta recebe a mesma resposta de senha incorreta");
        Check(await endpoint.LoginBeneficiario(new LoginCpfBeneficiarioVm { Cpf = titular.Cpf, Senha = "senha-errada" }, CancellationToken.None) is UnauthorizedResult,
            "senha incorreta mantém resposta de credenciais inválidas");
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception("Área do beneficiário: " + message);
        Console.WriteLine("PASS: Área do beneficiário - " + message);
    }

    private sealed class MemoryRepository<T> : IEntityRepository<T> where T : class
    {
        public List<T> Items { get; } = [];
        public Task<List<T>> ListarAsync(Expression<Func<T, bool>>? filtro, CancellationToken ct, params Expression<Func<T, object>>[] includes)
            => Task.FromResult((filtro is null ? Items : Items.Where(filtro.Compile())).ToList());
        public Task<T?> ObterAsync(Expression<Func<T, bool>> filtro, CancellationToken ct, params Expression<Func<T, object>>[] includes)
            => Task.FromResult(Items.SingleOrDefault(filtro.Compile()));
        public Task<bool> ExisteAsync(Expression<Func<T, bool>> filtro, CancellationToken ct)
            => Task.FromResult(Items.Any(filtro.Compile()));
        public void Adicionar(T entidade) => Items.Add(entidade);
        public void Remover(T entidade) => Items.Remove(entidade);
    }

    private sealed class MemoryTransaction : IRepositoryTransaction { public Task CommitAsync(CancellationToken ct) => Task.CompletedTask; public ValueTask DisposeAsync() => ValueTask.CompletedTask; }

    private sealed class MemoryWork : IUnitOfWork
    {
        public Task SalvarAsync(CancellationToken ct) => Task.CompletedTask;
        public Task<IRepositoryTransaction> BloquearUsuariosAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<IRepositoryTransaction> BloquearConfirmacaoAsync(string cpf, CancellationToken ct) => Task.FromResult<IRepositoryTransaction>(new MemoryTransaction());
    }
}
