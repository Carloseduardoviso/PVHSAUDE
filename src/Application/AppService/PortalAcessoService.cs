using Microsoft.AspNetCore.Identity;
using System.Security.Cryptography;
using PVHSAUDE.Application.Interface;
using PVHSAUDE.Application.ViewModels;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;
using PVHSAUDE.Domain.Interfaces.Repository;

namespace PVHSAUDE.Application.AppService;

public class PortalAcessoService(
    IEntityRepository<Usuario> usuarios,
    IEntityRepository<Beneficiario> beneficiarios,
    IEntityRepository<Plano> planos,
    IUnitOfWork work,
    IPasswordHasher<Usuario> hasher,
    IEntityRepository<RecuperacaoSenhaBeneficiario>? recuperacoes = null,
    IEntityRepository<EmpresaBeneficiada>? empresasBeneficiadas = null,
    IEntityRepository<VerificacaoAcessoBeneficiario>? verificacoes = null) : IPortalAcessoService
{
    public async Task RegistrarAsync(CadastroAcessoBeneficiarioVm model, CancellationToken ct)
    {
        var cpf = Digitos(model.Cpf);
        if (cpf.Length != 11 || string.IsNullOrWhiteSpace(model.Senha))
            throw new ServiceException(ServiceError.Validation, "Informe CPF e senha válidos.");
        await using var transacao = await work.BloquearConfirmacaoAsync(cpf, ct);
        var titular = await EncontrarTitularDoCpfAsync(cpf, ct);
        var nomeCadastrado = Digitos(titular.Cpf) == cpf ? titular.Nome : titular.Dependentes.Single(x => Digitos(x.Cpf) == cpf).Nome;
        if (await usuarios.ExisteAsync(x => x.Role == Role.Beneficiario && x.CpfSolicitado == cpf, ct))
            throw new ServiceException(ServiceError.Conflict, "Este CPF já possui acesso. Use a tela de login.", true);

        var usuarioId = Guid.NewGuid();
        var emailInterno = $"acesso-{usuarioId:N}@pvh.local";
        var conta = new Usuario
        {
            Id = usuarioId, NomeCompleto = nomeCadastrado, Email = emailInterno, EmailNormalizado = emailInterno.ToUpperInvariant(),
            CpfSolicitado = cpf, BeneficiarioId = titular.Id, Role = Role.Beneficiario, Ativo = true, MenusPermitidos = "", CriadoEmUtc = DateTime.UtcNow
        };
        conta.SenhaHash = hasher.HashPassword(conta, model.Senha);
        usuarios.Adicionar(conta);
        try
        {
            await work.SalvarAsync(ct);
            await transacao.CommitAsync(ct);
        }
        catch (RegistroDuplicadoException)
        { throw new ServiceException(ServiceError.Conflict, "Este CPF já possui acesso.", true); }
    }

    public async Task AtivarCredencialAsync(AtivacaoCredencialBeneficiarioVm model, CancellationToken ct)
    {
        const string mensagem = "Não foi possível ativar o acesso. Verifique os dados ou solicite uma credencial à administração.";
        var cpf = Digitos(model.Cpf ?? "");
        if (cpf.Length != 11 || string.IsNullOrWhiteSpace(model.CredencialTemporaria) ||
            model.CredencialTemporaria.Length > 128 || string.IsNullOrWhiteSpace(model.NovaSenha) ||
            model.NovaSenha.Length is < 8 or > 128)
            throw new ServiceException(ServiceError.Validation, mensagem);

        await using var transacao = await work.BloquearConfirmacaoAsync(cpf, ct);
        var contas = await usuarios.ListarAsync(x => x.Role == Role.Beneficiario &&
            x.CpfSolicitado == cpf && x.Ativo && x.BeneficiarioId != null, ct);
        if (contas.Count != 1)
            throw new ServiceException(ServiceError.Validation, mensagem);
        var conta = await usuarios.ObterAsync(x => x.Id == contas[0].Id, ct)
            ?? throw new ServiceException(ServiceError.Validation, mensagem);
        if (conta.BeneficiarioId is not Guid beneficiarioId || !conta.Ativo || conta.CpfSolicitado != cpf)
            throw new ServiceException(ServiceError.Validation, mensagem);

        var titular = await beneficiarios.ObterAsync(x => x.Id == beneficiarioId, ct, x => x.Dependentes);
        if (titular is null || (Digitos(titular.Cpf) == cpf ? 1 : 0) +
            titular.Dependentes.Count(x => Digitos(x.Cpf) == cpf) != 1)
            throw new ServiceException(ServiceError.Validation, mensagem);

        if (hasher.VerifyHashedPassword(conta, conta.SenhaHash, model.CredencialTemporaria) == PasswordVerificationResult.Failed ||
            hasher.VerifyHashedPassword(conta, conta.SenhaHash, model.NovaSenha) != PasswordVerificationResult.Failed)
            throw new ServiceException(ServiceError.Validation, mensagem);

        conta.SenhaHash = hasher.HashPassword(conta, model.NovaSenha);
        conta.VersaoCredencial = Guid.NewGuid();
        await InvalidarConfirmacoesPendentesAsync(conta.Id, ct);
        if (recuperacoes is not null)
        {
            var pendentes = await recuperacoes.ListarAsync(x => x.UsuarioId == conta.Id && x.ConsumidoEmUtc == null, ct);
            foreach (var resumo in pendentes)
            {
                var codigo = await recuperacoes.ObterAsync(x => x.Id == resumo.Id, ct);
                codigo?.Consumir(DateTime.UtcNow);
            }
        }
        await work.SalvarAsync(ct);
        await transacao.CommitAsync(ct);
    }
    public async Task<List<AcessoBeneficiarioPendenteVm>> ListarPendentesAsync(CancellationToken ct) =>
        (await usuarios.ListarAsync(x => x.Role == Role.Beneficiario && !x.Ativo && x.BeneficiarioId == null, ct))
        .OrderBy(x => x.NomeCompleto)
        .Select(x => new AcessoBeneficiarioPendenteVm(x.Id, x.NomeCompleto, x.Email, x.CpfSolicitado ?? ""))
        .ToList();

    public async Task<List<ContaAcessoBeneficiarioVm>> ListarContasAsync(CancellationToken ct) =>
        (await usuarios.ListarAsync(x => x.Role == Role.Beneficiario && x.BeneficiarioId != null, ct))
        .OrderBy(x => x.NomeCompleto)
        .Select(x => new ContaAcessoBeneficiarioVm(x.Id, x.NomeCompleto, x.CpfSolicitado ?? "", x.Ativo, x.CriadoEmUtc, x.UltimoLoginUtc))
        .ToList();

    public async Task DefinirBloqueioAsync(Guid usuarioId, bool bloquear, CancellationToken ct)
    {
        if (usuarioId == Guid.Empty)
            throw new ServiceException(ServiceError.Validation, "Conta inválida.");
        var resumo = await usuarios.ListarAsync(x => x.Id == usuarioId && x.Role == Role.Beneficiario, ct);
        var cpf = resumo.SingleOrDefault()?.CpfSolicitado;
        if (string.IsNullOrEmpty(cpf) || cpf.Length != 11 || resumo[0].BeneficiarioId is null)
            throw new ServiceException(ServiceError.Validation, "A conta deve estar vinculada a um beneficiário.");
        await using var transacao = await work.BloquearConfirmacaoAsync(cpf, ct);
        var conta = await usuarios.ObterAsync(x => x.Id == usuarioId && x.Role == Role.Beneficiario, ct)
            ?? throw new ServiceException(ServiceError.NotFound);
        if (conta.BeneficiarioId is not Guid vinculoId || conta.CpfSolicitado != cpf)
            throw new ServiceException(ServiceError.Validation, "Conta sem vínculo válido.");
        var titular = await beneficiarios.ObterAsync(x => x.Id == vinculoId, ct, x => x.Dependentes);
        if (titular is null || Digitos(titular.Cpf) != cpf && !titular.Dependentes.Any(x => Digitos(x.Cpf) == cpf))
            throw new ServiceException(ServiceError.Validation, "Vínculo do CPF não encontrado.");
        if (conta.Ativo == bloquear)
        {
            conta.Ativo = !bloquear;
            conta.VersaoCredencial = Guid.NewGuid();
            if (bloquear) await InvalidarConfirmacoesPendentesAsync(conta.Id, ct);
            if (bloquear && recuperacoes is not null)
            {
                var pendentes = await recuperacoes.ListarAsync(
                    x => x.UsuarioId == conta.Id && x.ConsumidoEmUtc == null, ct);
                foreach (var resumoCodigo in pendentes)
                {
                    var codigo = await recuperacoes.ObterAsync(x => x.Id == resumoCodigo.Id, ct);
                    codigo?.Consumir(DateTime.UtcNow);
                }
            }
            await work.SalvarAsync(ct);
        }
        await transacao.CommitAsync(ct);
    }

    public async Task AprovarAsync(Guid usuarioId, Guid beneficiarioId, CancellationToken ct)
    {
        var conta = await usuarios.ObterAsync(x => x.Id == usuarioId && x.Role == Role.Beneficiario, ct)
            ?? throw new ServiceException(ServiceError.NotFound);
        var beneficiario = await beneficiarios.ObterAsync(x => x.Id == beneficiarioId, ct, x => x.Dependentes)
            ?? throw new ServiceException(ServiceError.NotFound);
        if (conta.BeneficiarioId is not null || conta.Ativo ||
            Digitos(beneficiario.Cpf) != conta.CpfSolicitado && !beneficiario.Dependentes.Any(x => Digitos(x.Cpf) == conta.CpfSolicitado))
            throw new ServiceException(ServiceError.Validation, "O CPF da solicitação deve ser igual ao do beneficiário e a conta deve estar pendente.");
        if (await usuarios.ExisteAsync(x => x.BeneficiarioId == beneficiarioId && x.CpfSolicitado == conta.CpfSolicitado, ct))
            throw new ServiceException(ServiceError.Conflict, "Este beneficiário já possui acesso.", true);

        throw new ServiceException(ServiceError.Validation, "Use a emissao de credencial apos verificar a identidade.");
    }

    public async Task<AcessoBeneficiarioEmitidoVm> EmitirAcessoAsync(string cpfInformado, CancellationToken ct)
    {
        var cpf = Digitos(cpfInformado);
        if (cpf.Length != 11) throw new ServiceException(ServiceError.Validation, "Informe um CPF completo.");
        await using var transacao = await work.BloquearConfirmacaoAsync(cpf, ct);
        var titular = await EncontrarTitularDoCpfAsync(cpf, ct);
        var pessoa = Digitos(titular.Cpf) == cpf ? titular.Nome : titular.Dependentes.Single(x => Digitos(x.Cpf) == cpf).Nome;
        var contas = await usuarios.ListarAsync(x => x.Role == Role.Beneficiario && x.CpfSolicitado == cpf, ct);
        if (contas.Any(x => x.BeneficiarioId is not null && !x.Ativo))
            throw new ServiceException(ServiceError.Conflict, "A conta está bloqueada. Solicite reativação administrativa.", true);
        if (contas.Count > 1 || contas.Any(x => x.BeneficiarioId != null && x.BeneficiarioId != titular.Id))
            throw new ServiceException(ServiceError.Conflict, "CPF já possui acesso em outro cadastro.", true);
        var resumo = contas.SingleOrDefault();
        var conta = resumo is null ? null : await usuarios.ObterAsync(x => x.Id == resumo.Id, ct);
        if (conta is null)
        {
            var id = Guid.NewGuid();
            var emailInterno = $"acesso-{id:N}@pvh.local";
            conta = new Usuario
            {
                Id = id, NomeCompleto = pessoa, Email = emailInterno, EmailNormalizado = emailInterno.ToUpperInvariant(),
                CpfSolicitado = cpf, Role = Role.Beneficiario, MenusPermitidos = "", CriadoEmUtc = DateTime.UtcNow
            };
            usuarios.Adicionar(conta);
        }
        conta.NomeCompleto = pessoa;
        conta.BeneficiarioId = titular.Id;
        conta.Ativo = true;
        var senha = Convert.ToBase64String(RandomNumberGenerator.GetBytes(18)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        conta.SenhaHash = hasher.HashPassword(conta, senha);
        conta.VersaoCredencial = Guid.NewGuid();
        await InvalidarConfirmacoesPendentesAsync(conta.Id, ct);
        if (recuperacoes is not null)
        {
            var pendentes = await recuperacoes.ListarAsync(
                x => x.UsuarioId == conta.Id && x.ConsumidoEmUtc == null, ct);
            foreach (var resumoCodigo in pendentes)
            {
                var codigo = await recuperacoes.ObterAsync(x => x.Id == resumoCodigo.Id, ct);
                codigo?.Consumir(DateTime.UtcNow);
            }
        }
        try
        {
            await work.SalvarAsync(ct);
            await transacao.CommitAsync(ct);
        }
        catch (RegistroDuplicadoException)
        { throw new ServiceException(ServiceError.Conflict, "Já existe acesso para este CPF.", true); }
        return new AcessoBeneficiarioEmitidoVm(pessoa, cpf, senha);
    }

    public async Task<AreaBeneficiarioVm> MinhaAreaAsync(Guid usuarioId, CancellationToken ct)
    {
        var conta = await usuarios.ObterAsync(x => x.Id == usuarioId && x.Role == Role.Beneficiario && x.Ativo, ct);
        if (conta?.BeneficiarioId is not Guid beneficiarioId)
            throw new ServiceException(ServiceError.Unauthorized);
        var beneficiario = await beneficiarios.ObterAsync(x => x.Id == beneficiarioId, ct, x => x.Dependentes)
            ?? throw new ServiceException(ServiceError.NotFound);
        var cpfAcesso = conta.CpfSolicitado;
        var ehTitular = cpfAcesso == Digitos(beneficiario.Cpf);
        var dependentesDoCpf = ehTitular ? new List<Dependente>() : beneficiario.Dependentes.Where(x => Digitos(x.Cpf) == cpfAcesso).ToList();
        if (!ehTitular && dependentesDoCpf.Count != 1) throw new ServiceException(ServiceError.Unauthorized);
        var dependente = dependentesDoCpf.FirstOrDefault();
        if (!ehTitular && dependente is null) throw new ServiceException(ServiceError.Unauthorized);
        var plano = await planos.ObterAsync(x => x.Id == beneficiario.PlanoId, ct);
        var empresa = beneficiario.TipoPessoa == TipoPessoa.Juridica && beneficiario.EmpresaBeneficiadaId.HasValue && empresasBeneficiadas is not null
            ? await empresasBeneficiadas.ObterAsync(x => x.Id == beneficiario.EmpresaBeneficiadaId.Value, ct)
            : null;
        return new AreaBeneficiarioVm(
            dependente?.Id ?? beneficiario.Id, dependente?.Codigo ?? beneficiario.Codigo,
            dependente?.Nome ?? beneficiario.Nome, dependente?.Cpf ?? beneficiario.Cpf,
            dependente?.DataNascimento ?? beneficiario.DataNascimento,
            ehTitular ? beneficiario.Telefone : null, ehTitular ? beneficiario.Email : null, ehTitular ? beneficiario.Endereco : null,
            plano?.Nome ?? "Plano indisponível", ehTitular ? plano?.Valor : null, plano?.Periodicidade ?? Periodicidade.Mensal,
            beneficiario.DataInicio, beneficiario.DataValidade, beneficiario.Status,
            ehTitular ? beneficiario.Dependentes.Select(x => new AreaDependenteVm(x.Codigo, x.Nome, x.Cpf, x.DataNascimento, x.GrauParentesco, beneficiario.DataValidade)).ToList() : [],
            !ehTitular, dependente?.GrauParentesco, dependente is null ? null : Dependente.Valor,
            TipoPessoa: beneficiario.TipoPessoa, EmpresaNome: empresa?.NomeFantasia,
            EmpresaImagemUrl: empresa?.ImagemUrl);
    }

    private async Task InvalidarConfirmacoesPendentesAsync(Guid usuarioId, CancellationToken ct)
    {
        if (verificacoes is null) return;
        var pendentes = await verificacoes.ListarAsync(x => x.UsuarioId == usuarioId && x.ConsumidoEmUtc == null, ct);
        foreach (var resumo in pendentes)
        {
            var codigo = await verificacoes.ObterAsync(x => x.Id == resumo.Id, ct);
            codigo?.Consumir(DateTime.UtcNow);
        }
    }

    private static string Digitos(string value) => new(value.Where(char.IsDigit).ToArray());

    private async Task<Beneficiario> EncontrarTitularDoCpfAsync(string cpf, CancellationToken ct)
    {
        var encontrados = await beneficiarios.ListarAsync(x => x.Cpf.Replace(".", "").Replace("-", "") == cpf || x.Dependentes.Any(d => d.Cpf.Replace(".", "").Replace("-", "") == cpf), ct, x => x.Dependentes);
        if (encontrados.Count == 0)
            throw new ServiceException(ServiceError.Validation, "Não existe carteirinha para o CPF informado. Antes de criar sua conta, solicite a carteirinha em 'Peça sua carteirinha'.");
        if (encontrados.Count != 1 || (Digitos(encontrados[0].Cpf) == cpf ? 1 : 0) + encontrados[0].Dependentes.Count(x => Digitos(x.Cpf) == cpf) != 1)
            throw new ServiceException(ServiceError.Conflict, "CPF encontrado em mais de um cadastro. Fale com a equipe da PVH Saúde.", true);
        return encontrados[0];
    }
}
