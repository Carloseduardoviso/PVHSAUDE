using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using PVHSAUDE.Application.AppService;
using PVHSAUDE.Application.Interface;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;
using PVHSAUDE.Domain.Interfaces.Repository;
using PVHSAUDE.Infra.Helper.Settings;

namespace PVHSAUDE.Api.Services;

public sealed class RecuperacaoSenhaBeneficiarioService(
    IEntityRepository<Usuario> usuarios,
    IEntityRepository<Beneficiario> beneficiarios,
    IEntityRepository<RecuperacaoSenhaBeneficiario> recuperacoes,
    IUnitOfWork work,
    IEmailSender remetente,
    TimeProvider clock,
    IOptions<JwtSetting> settings,
    IPasswordHasher<Usuario> hasher,
    ILogger<RecuperacaoSenhaBeneficiarioService> logger,
    IEntityRepository<VerificacaoAcessoBeneficiario> verificacoes) : IRecuperacaoSenhaBeneficiario
{
    private const string MensagemInvalida = "Código inválido, expirado ou conta indisponível. Solicite outro código.";

    public async Task SolicitarAsync(string cpfInformado, CancellationToken ct)
    {
        var cpf = Digitos(cpfInformado);
        if (cpf.Length != 11) return;
        string? emailDestino = null;
        string? codigo = null;

        await using (var bloqueio = await work.BloquearConfirmacaoAsync(cpf, ct))
        {
            var contas = await usuarios.ListarAsync(x =>
                x.CpfSolicitado == cpf && x.Role == Role.Beneficiario && x.Ativo && x.BeneficiarioId != null, ct);
            if (contas.Count != 1 || contas[0].BeneficiarioId is not Guid titularId) return;
            var conta = contas[0];
            var titular = await beneficiarios.ObterAsync(x => x.Id == titularId, ct, x => x.Dependentes);
            if (titular is null) return;
            var ehTitular = titular.Cpf == cpf;
            var dependentes = titular.Dependentes.Where(x => x.Cpf == cpf).ToList();
            if ((ehTitular ? 1 : 0) + dependentes.Count != 1) return;
            var email = ehTitular ? titular.Email : dependentes[0].Email;
            if (string.IsNullOrWhiteSpace(email) || !MailAddress.TryCreate(email, out var endereco)) return;

            var agora = clock.GetUtcNow().UtcDateTime;
            var existentes = await recuperacoes.ListarAsync(x => x.UsuarioId == conta.Id, ct);
            if (existentes.Any(x => x.CriadoEmUtc > agora.AddMinutes(-2))) return;

            codigo = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
            emailDestino = endereco.Address;
            recuperacoes.Adicionar(new RecuperacaoSenhaBeneficiario(conta.Id, titular.Id, emailDestino,
                Hash(conta.Id, codigo), agora, TimeSpan.FromMinutes(10)));
            await work.SalvarAsync(ct);
            await bloqueio.CommitAsync(ct);
            logger.LogInformation("Recuperação de senha solicitada para usuário {UsuarioId}.", conta.Id);
        }

        if (emailDestino is not null && codigo is not null)
        {
            try
            {
                await remetente.EnviarAsync(emailDestino, "PVH Saúde - recuperação de senha",
                $"Seu código de recuperação é {codigo}. Ele expira em 10 minutos. Não compartilhe este código.",
                $"<p>Seu código de recuperação de acesso à PVH Saúde é <strong>{codigo}</strong>.</p><p>Ele expira em 10 minutos. Não compartilhe este código.</p>", ct);
                logger.LogInformation("Mensagem de recuperação de senha enviada.");
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogWarning("Falha no envio de e-mail de segurança. Tipo: {TipoFalha}.", ex.GetType().Name);
            }
        }
    }

    public async Task RedefinirAsync(string cpfInformado, string codigo, string novaSenha, CancellationToken ct)
    {
        var cpf = Digitos(cpfInformado);
        if (cpf.Length != 11 || codigo is null || codigo.Length != 6 || !codigo.All(char.IsAsciiDigit) ||
            string.IsNullOrWhiteSpace(novaSenha) || novaSenha.Length is < 8 or > 128)
            throw new ServiceException(ServiceError.Validation, MensagemInvalida);

        await using var bloqueio = await work.BloquearConfirmacaoAsync(cpf, ct);
        var contas = await usuarios.ListarAsync(x =>
            x.CpfSolicitado == cpf && x.Role == Role.Beneficiario && x.Ativo && x.BeneficiarioId != null, ct);
        if (contas.Count != 1)
            throw new ServiceException(ServiceError.Validation, MensagemInvalida);

        var conta = await usuarios.ObterAsync(x => x.Id == contas[0].Id, ct)
            ?? throw new ServiceException(ServiceError.Validation, MensagemInvalida);
        var agora = clock.GetUtcNow().UtcDateTime;
        var existentes = await recuperacoes.ListarAsync(x => x.UsuarioId == conta.Id, ct);
        var ultimaResumo = existentes.OrderByDescending(x => x.CriadoEmUtc).FirstOrDefault();
        if (ultimaResumo is null)
            throw new ServiceException(ServiceError.Validation, MensagemInvalida);
        var ultima = await recuperacoes.ObterAsync(x => x.Id == ultimaResumo.Id, ct)
            ?? throw new ServiceException(ServiceError.Validation, MensagemInvalida);
        if (!ultima.PodeValidar(agora) || ultima.BeneficiarioId != conta.BeneficiarioId)
            throw new ServiceException(ServiceError.Validation, MensagemInvalida);

        ultima.RegistrarTentativa();
        var esperado = Convert.FromHexString(ultima.CodigoHash);
        var informado = Convert.FromHexString(Hash(conta.Id, codigo));
        if (!CryptographicOperations.FixedTimeEquals(esperado, informado))
        {
            await work.SalvarAsync(ct);
            await bloqueio.CommitAsync(ct);
            logger.LogWarning("Código de recuperação incorreto para usuário {UsuarioId}.", conta.Id);
            throw new ServiceException(ServiceError.Validation, MensagemInvalida);
        }

        var titular = await beneficiarios.ObterAsync(x => x.Id == ultima.BeneficiarioId, ct, x => x.Dependentes);
        var ehTitular = titular?.Cpf == cpf;
        var dependentes = titular?.Dependentes.Where(x => x.Cpf == cpf).ToList() ?? [];
        if (titular is null || (ehTitular ? 1 : 0) + dependentes.Count != 1)
            throw new ServiceException(ServiceError.Validation, MensagemInvalida);
        var enderecoAtual = ehTitular ? titular.Email : dependentes[0].Email;
        if (!string.Equals(enderecoAtual?.Trim(), ultima.Destinatario, StringComparison.OrdinalIgnoreCase))
            throw new ServiceException(ServiceError.Validation, MensagemInvalida);

        conta.SenhaHash = hasher.HashPassword(conta, novaSenha);
        conta.VersaoCredencial = Guid.NewGuid();
        ultima.Consumir(agora);
        var confirmacoesPendentes = await verificacoes.ListarAsync(
            x => x.UsuarioId == conta.Id && x.ConsumidoEmUtc == null, ct);
        foreach (var resumo in confirmacoesPendentes)
        {
            var confirmacao = await verificacoes.ObterAsync(x => x.Id == resumo.Id, ct);
            confirmacao?.Consumir(agora);
        }
        await work.SalvarAsync(ct);
        await bloqueio.CommitAsync(ct);
        logger.LogInformation("Senha redefinida e sessões revogadas para usuário {UsuarioId}.", conta.Id);
    }

    private static string Digitos(string? texto) => new((texto ?? "").Where(char.IsDigit).ToArray());

    private string Hash(Guid id, string codigo)
    {
        var segredo = Encoding.UTF8.GetBytes(settings.Value.SecretKey);
        var chave = HMACSHA256.HashData(segredo, Encoding.UTF8.GetBytes("PVHSAUDE:beneficiario:recuperacao:v1"));
        return Convert.ToHexString(HMACSHA256.HashData(chave,
            Encoding.UTF8.GetBytes(id.ToString("N") + ":" + codigo)));
    }
}
