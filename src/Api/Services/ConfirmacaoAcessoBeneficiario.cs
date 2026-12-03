using System.Net.Mail;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using System.Text;
using Microsoft.Extensions.Options;
using PVHSAUDE.Application.AppService;
using PVHSAUDE.Application.Interface;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;
using PVHSAUDE.Domain.Interfaces.Repository;
using PVHSAUDE.Infra.Helper.Settings;

namespace PVHSAUDE.Api.Services;

public sealed class ConfirmacaoAcessoBeneficiario(
    IEntityRepository<Usuario> usuarios,
    IEntityRepository<Beneficiario> beneficiarios,
    IEntityRepository<VerificacaoAcessoBeneficiario> verificacoes,
    IUnitOfWork work,
    IEmailSender remetente,
    TimeProvider clock,
    IOptions<JwtSetting> settings,
    ILogger<ConfirmacaoAcessoBeneficiario> logger,
    IPasswordHasher<Usuario> hasher) : IConfirmacaoAcessoBeneficiario
{
    private const string MensagemInvalida = "Não foi possível validar o código. Solicite outro código ou contate o suporte.";

    public async Task SolicitarAsync(string cpfInformado, CancellationToken ct)
    {
        var cpf = Digitos(cpfInformado);
        if (cpf.Length != 11) return;
        string? emailDestino = null;
        string? codigo = null;

        await using (var bloqueio = await work.BloquearConfirmacaoAsync(cpf, ct))
        {
            var contas = await usuarios.ListarAsync(x => x.CpfSolicitado == cpf && x.Role == Role.Beneficiario, ct);
            if (contas.Count != 1 || contas[0].Ativo || contas[0].BeneficiarioId is not null) return;
            var conta = contas[0];

            var encontrados = await beneficiarios.ListarAsync(x => x.Cpf == cpf || x.Dependentes.Any(d => d.Cpf == cpf), ct, x => x.Dependentes);
            if (encontrados.Count != 1) return;

            var titular = encontrados[0];
            var ehTitular = titular.Cpf == cpf;
            var dependentes = titular.Dependentes.Where(d => d.Cpf == cpf).ToList();
            if ((ehTitular ? 1 : 0) + dependentes.Count != 1) return;
            var email = ehTitular ? titular.Email : dependentes[0].Email;
            if (string.IsNullOrWhiteSpace(email) || !MailAddress.TryCreate(email, out var endereco)) return;

            var agora = clock.GetUtcNow().UtcDateTime;
            var existentes = await verificacoes.ListarAsync(x => x.UsuarioId == conta.Id, ct);
            if (existentes.Any(x => x.CriadoEmUtc > agora.AddMinutes(-2))) return;

            codigo = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
            emailDestino = endereco.Address;
            verificacoes.Adicionar(new VerificacaoAcessoBeneficiario(conta.Id, titular.Id, emailDestino,
                Hash(conta.Id, codigo), agora, TimeSpan.FromMinutes(10)));
            await work.SalvarAsync(ct);
            await bloqueio.CommitAsync(ct);
            logger.LogInformation("Verificação de acesso criada para usuário {UsuarioId}.", conta.Id);
        }

        // O SMTP não deve manter aberta uma transação com bloqueio de cadastro.
        if (emailDestino is not null && codigo is not null)
        {
            try
            {
                await remetente.EnviarAsync(emailDestino, "PVH Saúde - confirmação de acesso",
                $"Seu código de confirmação é {codigo}. Ele expira em 10 minutos. Não compartilhe este código.",
                $"<p>Seu código de confirmação de acesso à PVH Saúde é <strong>{codigo}</strong>.</p><p>Ele expira em 10 minutos. Não compartilhe este código.</p>", ct);
                logger.LogInformation("Mensagem de confirmação enviada para cadastro pendente.");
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

    public async Task ConfirmarAsync(string cpfInformado, string codigo, string novaSenha, CancellationToken ct)
    {
        var cpf = Digitos(cpfInformado);
        if (cpf.Length != 11 || codigo.Length != 6 || !codigo.All(char.IsAsciiDigit) ||
            string.IsNullOrWhiteSpace(novaSenha) || novaSenha.Length is < 8 or > 128)
            throw new ServiceException(ServiceError.Validation, MensagemInvalida);

        await using var bloqueio = await work.BloquearConfirmacaoAsync(cpf, ct);
        var contas = await usuarios.ListarAsync(x => x.CpfSolicitado == cpf && x.Role == Role.Beneficiario, ct);
        if (contas.Count != 1 || contas[0].Ativo || contas[0].BeneficiarioId is not null)
            throw new ServiceException(ServiceError.Validation, MensagemInvalida);

        // ListarAsync usa AsNoTracking; recuperamos o registro por ObterAsync para persistir tentativas e consumo.
        var conta = await usuarios.ObterAsync(x => x.Id == contas[0].Id, ct)
            ?? throw new ServiceException(ServiceError.Validation, MensagemInvalida);
        var agora = clock.GetUtcNow().UtcDateTime;
        var existentes = await verificacoes.ListarAsync(x => x.UsuarioId == conta.Id, ct);
        var ultimaResumo = existentes.OrderByDescending(x => x.CriadoEmUtc).FirstOrDefault();
        if (ultimaResumo is null)
            throw new ServiceException(ServiceError.Validation, MensagemInvalida);

        var ultima = await verificacoes.ObterAsync(x => x.Id == ultimaResumo.Id, ct)
            ?? throw new ServiceException(ServiceError.Validation, MensagemInvalida);
        if (!ultima.PodeValidar(agora))
            throw new ServiceException(ServiceError.Validation, MensagemInvalida);

        ultima.RegistrarTentativa();
        var esperado = Convert.FromHexString(ultima.CodigoHash);
        var informado = Convert.FromHexString(Hash(conta.Id, codigo));
        if (!CryptographicOperations.FixedTimeEquals(esperado, informado))
        {
            await work.SalvarAsync(ct);
            await bloqueio.CommitAsync(ct);
            logger.LogWarning("Tentativa incorreta de confirmação para usuário {UsuarioId}.", conta.Id);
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

        // A senha pré-cadastrada não pode ser ativada por uma confirmação realizada pelo titular.
        conta.SenhaHash = hasher.HashPassword(conta, novaSenha);
        conta.VersaoCredencial = Guid.NewGuid();
        conta.BeneficiarioId = titular.Id;
        conta.Ativo = true;
        ultima.Consumir(agora);
        await work.SalvarAsync(ct);
        await bloqueio.CommitAsync(ct);
        logger.LogInformation("Acesso do beneficiário confirmado para usuário {UsuarioId}.", conta.Id);
    }

    private static string Digitos(string? texto) => new((texto ?? "").Where(char.IsDigit).ToArray());

    private string Hash(Guid id, string codigo)
    {
        // Deriva uma chave separada para o código a partir do segredo configurado do servidor.
        var segredo = Encoding.UTF8.GetBytes(settings.Value.SecretKey);
        var chave = HMACSHA256.HashData(segredo, Encoding.UTF8.GetBytes("PVHSAUDE:beneficiario:confirmacao:v1"));
        return Convert.ToHexString(HMACSHA256.HashData(chave,
            Encoding.UTF8.GetBytes(id.ToString("N") + ":" + codigo)));
    }
}
