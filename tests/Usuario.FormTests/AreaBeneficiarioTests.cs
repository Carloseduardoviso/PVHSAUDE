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
        var verificacoes = new MemoryRepository<VerificacaoAcessoBeneficiario>();
        var service = new PortalAcessoService(usuarios, beneficiarios, planos, new MemoryWork(), hasher, recuperacoes, null, verificacoes);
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
        Check(conta.Role == Role.Beneficiario && conta.Ativo && conta.BeneficiarioId == titular.Id && conta.CpfSolicitado == titular.Cpf,
            "cadastro automático vincula e ativa titular sem confirmação por e-mail");
        Check(!(await service.ListarPendentesAsync(CancellationToken.None)).Any(x => x.UsuarioId == conta.Id),
            "titular criado automaticamente não permanece pendente");
        Check((await service.MinhaAreaAsync(conta.Id, CancellationToken.None)).Nome == titular.Nome,
            "titular cadastrado acessa sua própria área imediatamente");
        var mapperCadastro = new MapperConfiguration(c => { c.AddExpressionMapping(); c.AddProfile<AutoMapperConfig>(); }, NullLoggerFactory.Instance).CreateMapper();
        var jwtCadastro = new AppJwtService(Options.Create(new JwtSetting { SecretKey = new string('x', 64), Issuer = "tests", Audience = "tests" }));
        var autenticacaoCadastro = new AuthService(usuarios, beneficiarios, new MemoryWork(), mapperCadastro, hasher, jwtCadastro);
        var loginNovoCadastro = await autenticacaoCadastro.LoginCpfAsync(new LoginCpfBeneficiarioVm { Cpf = titular.Cpf, Senha = "senha-segura-123" }, CancellationToken.None);
        Check(loginNovoCadastro.Usuario.UsuarioId == conta.Id, "senha escolhida no cadastro permite login imediato");
        Check(conta.CriadoEmUtc.HasValue && conta.UltimoLoginUtc.HasValue && conta.UltimoLoginUtc >= conta.CriadoEmUtc,
            "cadastro e login registram historico UTC");
        var historico = (await service.ListarContasAsync(CancellationToken.None)).Single(x => x.UsuarioId == conta.Id);
        Check(historico.CriadoEmUtc == conta.CriadoEmUtc && historico.UltimoLoginUtc == conta.UltimoLoginUtc,
            "listagem administrativa retorna historico da conta");
        var credencialTitular = await service.EmitirAcessoAsync(titular.Cpf, CancellationToken.None);
        Check(conta.Ativo && conta.BeneficiarioId == titular.Id,
            "emissão administrativa vincula e ativa titular após conferência de identidade");
        Check(conta.NomeCompleto == titular.Nome && conta.Email.StartsWith("acesso-") && conta.Email.EndsWith("@pvh.local"),
            "nome vem do cadastro administrativo e e-mail interno não é solicitado ao cliente");
        Check(hasher.VerifyHashedPassword(conta, conta.SenhaHash, "senha-segura-123") == PasswordVerificationResult.Failed &&
              hasher.VerifyHashedPassword(conta, conta.SenhaHash, credencialTitular.SenhaTemporaria) != PasswordVerificationResult.Failed,
            "senha escolhida no cadastro pendente é substituída por credencial administrativa");
        var confirmacaoAtivacao = new VerificacaoAcessoBeneficiario(conta.Id, titular.Id, "ana@example.com",
            "hash-confirmacao-ativacao", DateTime.UtcNow, TimeSpan.FromMinutes(10));
        verificacoes.Adicionar(confirmacaoAtivacao);
        var versaoAntesAtivacao = conta.VersaoCredencial;
        await service.AtivarCredencialAsync(new AtivacaoCredencialBeneficiarioVm(
            titular.Cpf, credencialTitular.SenhaTemporaria, "NovaSenhaPrimeiroAcesso123!"), CancellationToken.None);
        Check(hasher.VerifyHashedPassword(conta, conta.SenhaHash, "NovaSenhaPrimeiroAcesso123!") != PasswordVerificationResult.Failed &&
              conta.VersaoCredencial != versaoAntesAtivacao,
            "primeiro acesso troca a credencial administrativa e revoga sessões anteriores");
        Check(confirmacaoAtivacao.ConsumidoEmUtc is not null && !confirmacaoAtivacao.PodeValidar(DateTime.UtcNow),
            "primeiro acesso invalida confirmacao antiga pendente");
        try
        {
            await service.AtivarCredencialAsync(new AtivacaoCredencialBeneficiarioVm(
                titular.Cpf, credencialTitular.SenhaTemporaria, "SenhaInvasora123!"), CancellationToken.None);
            throw new Exception("Credencial temporária reutilizada.");
        }
        catch (ServiceException ex) when (ex.Error == ServiceError.Validation) { }
        Check(hasher.VerifyHashedPassword(conta, conta.SenhaHash, "NovaSenhaPrimeiroAcesso123!") != PasswordVerificationResult.Failed,
            "credencial consumida não pode ser reutilizada");
        try
        {
            await service.AtivarCredencialAsync(new AtivacaoCredencialBeneficiarioVm(
                "55544433322", "SenhaIncorreta123!", "SenhaInvasora123!"), CancellationToken.None);
            throw new Exception("Conta dependente ativada sem emissão.");
        }
        catch (ServiceException ex) when (ex.Error == ServiceError.Validation) { }
        Check(usuarios.Items.Count == 1, "ativação não cria conta nova sem autorização");
        credencialTitular = credencialTitular with { SenhaTemporaria = "NovaSenhaPrimeiroAcesso123!" };        var versaoAntesBloqueio = conta.VersaoCredencial;
        var confirmacaoBloqueio = new VerificacaoAcessoBeneficiario(conta.Id, titular.Id, "ana@example.com",
            "hash-confirmacao-bloqueio", DateTime.UtcNow, TimeSpan.FromMinutes(10));
        verificacoes.Adicionar(confirmacaoBloqueio);
        var codigoPendente = new RecuperacaoSenhaBeneficiario(conta.Id, titular.Id, "ana@example.com",
            "hash-ficticio", DateTime.UtcNow, TimeSpan.FromMinutes(10));
        recuperacoes.Adicionar(codigoPendente);
        await service.DefinirBloqueioAsync(conta.Id, true, CancellationToken.None);
        Check(codigoPendente.ConsumidoEmUtc is not null && !codigoPendente.PodeValidar(DateTime.UtcNow),
            "bloqueio administrativo invalida codigos de recuperacao pendentes");
        Check(confirmacaoBloqueio.ConsumidoEmUtc is not null && !confirmacaoBloqueio.PodeValidar(DateTime.UtcNow),
            "bloqueio administrativo invalida codigos de confirmacao pendentes");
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
        var confirmacaoReemissao = new VerificacaoAcessoBeneficiario(conta.Id, titular.Id, "ana@example.com",
            "hash-confirmacao-reemissao", DateTime.UtcNow, TimeSpan.FromMinutes(10));
        verificacoes.Adicionar(confirmacaoReemissao);
        var versaoAntesReemissao = conta.VersaoCredencial;
        var novaCredencial = await service.EmitirAcessoAsync(titular.Cpf, CancellationToken.None);
        Check(codigoReemissao.ConsumidoEmUtc is not null && !codigoReemissao.PodeValidar(DateTime.UtcNow),
            "reemissao administrativa invalida codigos de recuperacao pendentes");
        Check(confirmacaoReemissao.ConsumidoEmUtc is not null && !confirmacaoReemissao.PodeValidar(DateTime.UtcNow),
            "reemissao administrativa invalida codigos de confirmacao pendentes");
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
        Check(contaDependente.Ativo && contaDependente.BeneficiarioId == titular.Id,
            "dependente também recebe ativação automática");
        Check((await service.MinhaAreaAsync(contaDependente.Id, CancellationToken.None)).EhDependente,
            "dependente acessa sua área imediatamente após cadastro");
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
        titular.Atualizar(titular.Nome, "123.456.789-01", titular.DataNascimento, titular.Telefone, titular.Email, titular.Endereco, titular.PlanoId, titular.DataInicio, titular.DataValidade, titular.Status, titular.CredenciadoId);
        var dependenteFormatado = titular.Dependentes.Single();
        dependenteFormatado.Atualizar(dependenteFormatado.Nome, "555.444.333-22", dependenteFormatado.DataNascimento, dependenteFormatado.GrauParentesco, dependenteFormatado.Email);
        foreach (var cpfTeste in new[] { "12345678901", "123.456.789-01" })
        {
            var entrada = await auth.LoginCpfAsync(new LoginCpfBeneficiarioVm { Cpf = cpfTeste, Senha = credencialTitular.SenhaTemporaria }, CancellationToken.None);
            Check(entrada.Usuario.UsuarioId == conta.Id, "login titular com CPF armazenado formatado");
        }
        foreach (var cpfTeste in new[] { "55544433322", "555.444.333-22" })
        {
            var entrada = await auth.LoginCpfAsync(new LoginCpfBeneficiarioVm { Cpf = cpfTeste, Senha = credencialDependente.SenhaTemporaria }, CancellationToken.None);
            Check(entrada.Usuario.UsuarioId == contaDependente.Id, "login dependente com CPF armazenado formatado");
        }
        Check(!(await service.MinhaAreaAsync(conta.Id, CancellationToken.None)).EhDependente, "area titular com CPF formatado");
        Check((await service.MinhaAreaAsync(contaDependente.Id, CancellationToken.None)).EhDependente, "area dependente com CPF formatado");
        titular.Atualizar(titular.Nome, "12345678901", titular.DataNascimento, titular.Telefone, titular.Email, titular.Endereco, titular.PlanoId, titular.DataInicio, titular.DataValidade, titular.Status, titular.CredenciadoId);
        dependenteFormatado.Atualizar(dependenteFormatado.Nome, "55544433322", dependenteFormatado.DataNascimento, dependenteFormatado.GrauParentesco, dependenteFormatado.Email);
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
        Check(await cadastroEndpoint.Cadastro(new CadastroAcessoBeneficiarioVm { Cpf = "98765432100", Senha = "senha-segura-123" }, CancellationToken.None) is StatusCodeResult { StatusCode: 201 },
            "cadastro público cria conta elegível sem aprovação");
        Check(await cadastroEndpoint.Cadastro(new CadastroAcessoBeneficiarioVm { Cpf = titular.Cpf, Senha = "senha-segura-123" }, CancellationToken.None) is ConflictObjectResult,
            "cadastro público impede CPF duplicado");
        var semCarteirinha = await cadastroEndpoint.Cadastro(new CadastroAcessoBeneficiarioVm { Cpf = "99988877766", Senha = "senha-segura-123" }, CancellationToken.None);
        Check(semCarteirinha is ObjectResult { Value: ValidationProblemDetails },
            "cadastro público rejeita CPF sem carteirinha");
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

    public static async Task TestarElegibilidadeAsync()
    {
        var repo = new MemoryRepository<Beneficiario>();
        var hoje = new DateTime(2026, 12, 3);
        var titular = new Beneficiario("Titular teste", "00000000000", new DateTime(1990, 1, 1), Guid.NewGuid(), hoje, hoje.AddDays(30));
        titular.DefinirCodigo("T-001");
        var dependente = new Dependente(titular.Id, "Dependente teste", "00000000001", new DateTime(2010, 1, 1), GrauParentesco.Filho);
        dependente.DefinirCodigo("D-001");
        titular.Dependentes.Add(dependente);
        repo.Adicionar(titular);
        var mensalidades = new MemoryRepository<Mensalidade>();
        var pagamentos = new MemoryRepository<Pagamento>();
        var service = new ElegibilidadeCarteirinhaService(repo, new ConsultaInadimplenciaService(mensalidades, pagamentos));
        Task<bool> Consultar(Guid id, string codigo, DateTime data) => service.ConsultarAsync(id, codigo, data, CancellationToken.None);
        titular.DefinirStatus(StatusBeneficiario.Ativo);
        Check(await Consultar(titular.Id, titular.Codigo, hoje), "Elegibilidade titular ativo");
        Check(await Consultar(dependente.Id, dependente.Codigo, hoje), "Elegibilidade dependente ativo");
        Check(!await Consultar(dependente.Id, titular.Codigo, hoje), "Codigo de titular nao valida dependente");
        Check(!await Consultar(titular.Id, dependente.Codigo, hoje), "Codigo de dependente nao valida titular");
        Check(!await Consultar(Guid.NewGuid(), titular.Codigo, hoje), "Identificador desconhecido");
        Check(!await Consultar(Guid.Empty, titular.Codigo, hoje), "Identificador vazio");
        Check(!await Consultar(titular.Id, "", hoje), "Codigo vazio");
        Check(!await Consultar(titular.Id, titular.Codigo, hoje.AddDays(-1)), "Vigencia futura");
        Check(await Consultar(titular.Id, titular.Codigo, hoje.AddDays(30)), "Ultimo dia de vigencia");
        Check(!await Consultar(titular.Id, titular.Codigo, hoje.AddDays(31)), "Titular vencido");
        Check(!await Consultar(dependente.Id, dependente.Codigo, hoje.AddDays(31)), "Dependente vencido");
        foreach (var status in Enum.GetValues<StatusBeneficiario>().Where(s => s != StatusBeneficiario.Ativo))
        {
            titular.DefinirStatus(status);
            Check(!await Consultar(titular.Id, titular.Codigo, hoje), "Titular inapto: " + status);
            Check(!await Consultar(dependente.Id, dependente.Codigo, hoje), "Dependente inapto: " + status);
        }
        titular.DefinirStatus(StatusBeneficiario.Ativo);
        Check(await Consultar(dependente.Id, dependente.Codigo, hoje), "Elegibilidade restaurada");
        var contrato = new Contrato("TESTE", titular.Id, Guid.NewGuid(), 100, Periodicidade.Mensal, hoje.AddDays(-1), hoje.AddDays(-1));
        var mensalidade = new Mensalidade(contrato, 1);
        mensalidades.Adicionar(mensalidade);
        Check(!await Consultar(titular.Id, titular.Codigo, hoje), "Titular inadimplente inapto");
        Check(!await Consultar(dependente.Id, dependente.Codigo, hoje), "Dependente de inadimplente inapto");
        var usuario = Guid.NewGuid();
        var agora = new DateTimeOffset(hoje, TimeSpan.Zero);
        var parcial = new Pagamento(mensalidade, 40, hoje, "PIX", usuario, agora);
        pagamentos.Adicionar(parcial);
        Check(!await Consultar(titular.Id, titular.Codigo, hoje), "Pagamento parcial nao libera");
        pagamentos.Adicionar(new Pagamento(mensalidade, 60, hoje, "PIX", usuario, agora));
        Check(await Consultar(titular.Id, titular.Codigo, hoje), "Quitacao libera titular ativo");
        Check(await Consultar(dependente.Id, dependente.Codigo, hoje), "Quitacao libera dependente");
        parcial.Estornar(usuario, agora.AddMinutes(1), "Teste");
        Check(!await Consultar(titular.Id, titular.Codigo, hoje), "Estorno volta a bloquear");
        var segunda = new Mensalidade(new Contrato("TESTE-2", titular.Id, Guid.NewGuid(), 50, Periodicidade.Mensal, hoje.AddDays(-2), hoje.AddDays(-2)), 1);
        mensalidades.Adicionar(segunda);
        pagamentos.Adicionar(new Pagamento(mensalidade, 40, hoje, "PIX", usuario, agora));
        Check(!await Consultar(titular.Id, titular.Codigo, hoje), "Outra mensalidade vencida impede reativacao");
        pagamentos.Adicionar(new Pagamento(segunda, 50, hoje, "PIX", usuario, agora));
        Check(await Consultar(titular.Id, titular.Codigo, hoje), "Todas as dividas quitadas liberam titular");
        titular.DefinirStatus(StatusBeneficiario.Inativo);
        Check(!await Consultar(titular.Id, titular.Codigo, hoje), "Quitacao nao remove suspensao administrativa");
        Check(!await Consultar(dependente.Id, dependente.Codigo, hoje), "Quitacao nao libera dependente suspenso");
        titular.DefinirStatus(StatusBeneficiario.Ativo);
        Check(!await Consultar(titular.Id, titular.Codigo, hoje.AddDays(31)), "Quitacao nao prorroga validade");
        mensalidades.Remover(segunda);
        mensalidades.Remover(mensalidade);
        titular.Dependentes.Remove(dependente);
        Check(!await Consultar(dependente.Id, dependente.Codigo, hoje), "Dependente removido");
    }

    public static async Task TestarAutenticacaoCredenciadoAsync()
    {
        var usuarios = new MemoryRepository<Usuario>();
        var estabelecimentos = new MemoryRepository<Credenciado>();
        var hasher = new PasswordHasher<Usuario>();
        var senha = Guid.NewGuid().ToString("N");
        var tipo = Enum.GetValues<TipoCredenciado>().First();
        var estabelecimento = new Credenciado("Teste", "Teste", "00000000000000", null, null, null, null, null, null, null, null, tipo, StatusCredenciamento.Ativo);
        estabelecimentos.Adicionar(estabelecimento);
        var usuario = new Usuario { NomeCompleto = "Teste", Email = "teste@example.test", EmailNormalizado = "TESTE@EXAMPLE.TEST", Role = Role.Credenciado, Ativo = true };
        usuario.VincularCredenciado(estabelecimento.Id);
        usuario.SenhaHash = hasher.HashPassword(usuario, senha);
        usuarios.Adicionar(usuario);
        var auth = new AutenticacaoCredenciadoService(usuarios, estabelecimentos, hasher);
        Task<Usuario?> Login(string email, string password) => auth.AutenticarAsync(email, password, CancellationToken.None);
        Check(await Login(usuario.Email, senha) == usuario, "Credenciado ativo autenticado");
        Check(await Login(" TESTE@example.test ", senha) == usuario, "Email normalizado");
        Check(await Login(usuario.Email, "incorreta") is null, "Senha incorreta");
        Check(await Login("ausente@example.test", senha) is null, "Conta inexistente");
        Check(await Login("", senha) is null, "Email vazio");
        Check(await Login(usuario.Email, "") is null, "Senha vazia");
        usuario.Ativo = false;
        Check(await Login(usuario.Email, senha) is null, "Conta bloqueada");
        usuario.Ativo = true;
        foreach (var status in Enum.GetValues<StatusCredenciamento>().Where(s => s != StatusCredenciamento.Ativo))
        {
            estabelecimento.Atualizar("Teste", "Teste", "00000000000000", null, null, null, null, null, null, null, null, tipo, status);
            Check(await Login(usuario.Email, senha) is null, "Estabelecimento indisponivel: " + status);
        }
        estabelecimento.Atualizar("Teste", "Teste", "00000000000000", null, null, null, null, null, null, null, null, tipo, StatusCredenciamento.Ativo);
        Check(await Login(usuario.Email, senha) == usuario, "Estabelecimento reativado");
        var gestao = new GestaoAcessoCredenciadoService(usuarios, estabelecimentos, new MemoryWork(), hasher);
        var ct = CancellationToken.None;
        var versao = usuario.VersaoCredencial;
        await gestao.DefinirAtivoAsync(usuario.Id, false, ct);
        Check(!usuario.Ativo, "Gestao bloqueia conta");
        Check(usuario.VersaoCredencial != versao, "Bloqueio troca versao");
        Check(await Login(usuario.Email, senha) is null, "Login negado apos bloqueio");
        var bloqueada = usuario.VersaoCredencial;
        await gestao.DefinirAtivoAsync(usuario.Id, false, ct);
        Check(usuario.VersaoCredencial == bloqueada, "Bloqueio repetido idempotente");
        await gestao.DefinirAtivoAsync(usuario.Id, true, ct);
        Check(usuario.Ativo && usuario.VersaoCredencial != bloqueada && usuario.VersaoCredencial != versao, "Reativacao nao restaura versao anterior");
        Check(await Login(usuario.Email, senha) == usuario, "Novo login apos reativacao");
        var nova = usuario.VersaoCredencial;
        await gestao.DefinirAtivoAsync(usuario.Id, true, ct);
        Check(usuario.VersaoCredencial == nova, "Reativacao repetida idempotente");
        usuario.Role = Role.Administrador;
        Check(await Login(usuario.Email, senha) is null, "Administrador nao entra no portal");
        try { await gestao.DefinirAtivoAsync(usuario.Id, false, ct); throw new Exception("Gestao aceitou perfil interno"); }
        catch (ServiceException ex) when (ex.Error == ServiceError.NotFound) { Check(usuario.Ativo, "Gestao credenciado nao bloqueia administrador"); }
        usuario.Role = Role.Beneficiario;
        Check(await Login(usuario.Email, senha) is null, "Beneficiario nao entra no portal");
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
        public Task<IRepositoryTransaction> BloquearUsuariosAsync(CancellationToken ct) => Task.FromResult<IRepositoryTransaction>(new MemoryTransaction());
        public Task<IRepositoryTransaction> BloquearConfirmacaoAsync(string cpf, CancellationToken ct) => Task.FromResult<IRepositoryTransaction>(new MemoryTransaction());
    }
}
