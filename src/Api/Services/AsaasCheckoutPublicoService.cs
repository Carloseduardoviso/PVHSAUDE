using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Application.ViewModels;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

namespace PVHSAUDE.Api.Services;

public sealed record CheckoutPublicoCriado(string Token, DateTime ExpiraEmUtc);
public sealed record CheckoutPublicoSituacao(string Status, decimal Valor, string? UrlPagamento,
    string? Meio = null, string? PixCopiaCola = null, string? PixQrCodeBase64 = null,
    string? LinhaDigitavel = null);

/// <summary>
/// Token de 256 bits gerado pelo navegador, usado tanto para idempotencia como para
/// autorizar o acesso ao pedido. Apenas SHA-256 e armazenado no SQL.
/// Nunca disponibiliza dados pessoais em respostas publicas.
/// </summary>
public sealed class AsaasCheckoutPublicoService(
    Context db, AsaasAdesaoCheckoutService checkout, AsaasSandboxOperacoesClient asaas,
    IConfiguration config)
{
    private bool Habilitado() =>
        config.GetValue<bool>("Asaas:Enabled") &&
        string.Equals(config["Asaas:Environment"], "Sandbox", StringComparison.Ordinal) &&
        config.GetValue<bool>("Asaas:SandboxWritesEnabled") &&
        config.GetValue<bool>("Asaas:SandboxCheckoutEnabled") &&
        config.GetValue<bool>("Asaas:SandboxPublicCheckoutEnabled") &&
        !string.IsNullOrWhiteSpace(config["Asaas:ApiKey"]);

    /// <summary>Disponibilidade efetiva somente do Sandbox, sem divulgar a chave de API.</summary>
    public bool Disponivel => Habilitado();

    public static bool TokenValido(string? token) =>
        token is { Length: 64 } && token.All(Uri.IsHexDigit);

    private static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(token.ToUpperInvariant())));

    public async Task<CheckoutPublicoCriado> CriarAsync(
        string? token, IntencaoVendaEntradaVm pedido, CancellationToken ct)
    {
        if (!Habilitado()) throw new InvalidOperationException("Checkout publico em homologacao.");
        if (!TokenValido(token)) throw new ArgumentException("Token de solicitacao invalido.");
        ArgumentNullException.ThrowIfNull(pedido);
        if (string.IsNullOrWhiteSpace(pedido.Nome) || pedido.Nome.Length > 150 ||
            string.IsNullOrWhiteSpace(pedido.Email) || pedido.Email.Length > 254 ||
            string.IsNullOrWhiteSpace(pedido.Telefone) || pedido.Telefone.Length > 30 ||
            string.IsNullOrWhiteSpace(pedido.Cpf) || pedido.Cpf.Length > 20 ||
            pedido.QuantidadeDependentes is < 0 or > 5 ||
            pedido.Endereco is null || pedido.Endereco.Length > 500 ||
            pedido.Dependentes is null || pedido.Dependentes.Length > 4000)
            throw new ArgumentException("Dados da solicitacao invalidos.");
        var cpf = new string(pedido.Cpf.Where(char.IsAsciiDigit).ToArray());
        if (!CpfValido(cpf)) throw new ArgumentException("CPF invalido.");
        if (!pedido.DataNascimento.HasValue || pedido.DataNascimento.Value.Date > DateTime.UtcNow.Date.AddYears(-18) ||
            pedido.DataNascimento.Value.Date < DateTime.UtcNow.Date.AddYears(-120))
            throw new ArgumentException("Data de nascimento invalida para adesao.");
        ValidarDependentes(pedido.Dependentes, pedido.QuantidadeDependentes, cpf);
        var hash = Hash(token!);

        // O lock torna idempotente o POST mesmo entre multiplos processos da API.
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var recurso = "Asaas:SolicitacaoPublica:" + hash;
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"DECLARE @resultado int; EXEC @resultado=sp_getapplock @Resource={recurso}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=10000; IF @resultado < 0 THROW 50019, 'Bloqueio de pedido indisponivel.', 1;", ct);

        var existente = await db.AcessosPublicosIntencao.AsNoTracking()
            .SingleOrDefaultAsync(x => x.TokenHash == hash, ct);
        if (existente is not null)
        {
            var anterior = await db.IntencoesVenda.AsNoTracking()
                .SingleAsync(x => x.Id == existente.IntencaoVendaId, ct);
            // Nunca atualizar/substituir pedido usando token ja vinculado.
            if (existente.ExpiraEmUtc <= DateTime.UtcNow ||
                anterior.Nome != pedido.Nome.Trim() || anterior.Email != pedido.Email.Trim() ||
                anterior.Telefone != pedido.Telefone.Trim() || anterior.Cpf != cpf ||
                anterior.DataNascimento != pedido.DataNascimento.Value.Date ||
                anterior.PlanoId != pedido.PlanoId ||
                anterior.QuantidadeDependentes != pedido.QuantidadeDependentes ||
                anterior.Endereco != pedido.Endereco.Trim() ||
                anterior.Dependentes != pedido.Dependentes.Trim())
                throw new InvalidOperationException("Solicitacao ja vinculada ou expirada.");
            await tx.CommitAsync(ct);
            return new CheckoutPublicoCriado(token!, existente.ExpiraEmUtc);
        }

        var plano = await db.Planos.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == pedido.PlanoId && x.TipoPessoa == TipoPessoa.Fisica, ct)
            ?? throw new ArgumentException("Plano indisponivel.");
        if (plano.Valor <= 0) throw new ArgumentException("Plano sem valor definido.");

        var intencao = new IntencaoVenda(pedido.Nome, pedido.Email, pedido.Telefone, cpf,
            plano.Id, plano.Nome, plano.Valor, pedido.QuantidadeDependentes,
            pedido.Endereco, pedido.Dependentes, pedido.DataNascimento.Value);
        var acesso = new AcessoPublicoIntencao(intencao.Id, hash, DateTime.UtcNow.AddHours(24));
        db.IntencoesVenda.Add(intencao);
        db.AcessosPublicosIntencao.Add(acesso);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new CheckoutPublicoCriado(token!, acesso.ExpiraEmUtc);
    }

    public async Task<CheckoutPublicoSituacao?> ConsultarAsync(string? token, CancellationToken ct)
    {
        if (!Habilitado() || !TokenValido(token)) return null;
        var hash = Hash(token!);
        var acesso = await db.AcessosPublicosIntencao.AsNoTracking()
            .SingleOrDefaultAsync(x => x.TokenHash == hash && x.ExpiraEmUtc > DateTime.UtcNow, ct);
        if (acesso is null) return null;
        var pedido = await db.IntencoesVenda.AsNoTracking()
            .SingleAsync(x => x.Id == acesso.IntencaoVendaId, ct);
        var cobranca = await db.AsaasCobrancas.AsNoTracking()
            .SingleOrDefaultAsync(x => x.IntencaoVendaId == acesso.IntencaoVendaId, ct);
        string? url = null;
        string? codigoPix = null, imagemPix = null, linhaBoleto = null;
        if (cobranca?.CobrancaAsaasId is not null)
        {
            var remoto = await asaas.BuscarCobrancaAsync(cobranca.ReferenciaExterna, ct);
            var cliente = await db.AsaasClientes.AsNoTracking()
                .SingleOrDefaultAsync(x => x.IntencaoVendaId == acesso.IntencaoVendaId, ct);
            if (remoto is not null && remoto.Id == cobranca.CobrancaAsaasId &&
                remoto.Valor == cobranca.Valor && remoto.ClienteId == cliente?.ClienteAsaasId &&
                (remoto.Meio is null || remoto.Meio == cobranca.Meio))
            {
                // Cobranca recebida, cancelada ou adesao ja liquidada nao deve expor link reutilizavel.
                if (pedido.Status == StatusIntencaoVenda.AguardandoPagamento &&
                    remoto.Status is ("PENDING" or "OVERDUE"))
                    url = EnderecoSeguro(remoto.UrlFatura);
                if (url is not null && cobranca.Meio is ("PIX" or "BOLETO"))
                {
                    try
                    {
                        (codigoPix, imagemPix, linhaBoleto) = await asaas.ConsultarInstrucaoPagamentoAsync(
                            cobranca.CobrancaAsaasId, cobranca.Meio, ct);
                    }
                    catch (HttpRequestException) { /* Instrucao opcional: preservar link oficial. */ }
                    catch (System.Text.Json.JsonException) { /* Resposta remota invalida: ocultar instrucao. */ }
                    catch (ArgumentException) when (cobranca.Meio == "CREDIT_CARD") { /* Cartao usa pagina oficial. */ }
                }
            }
        }
        return new CheckoutPublicoSituacao(pedido.Status.ToString(), pedido.ValorTotal, url,
            url is null ? null : cobranca?.Meio, codigoPix, imagemPix, linhaBoleto);
    }

    public async Task<CheckoutPublicoSituacao?> EmitirAsync(
        string? token, string meio, CancellationToken ct)
    {
        if (!Habilitado() || !TokenValido(token)) return null;
        if (meio is not ("PIX" or "BOLETO" or "CREDIT_CARD"))
            throw new ArgumentException("Meio invalido.", nameof(meio));
        var hash = Hash(token!);
        var acesso = await db.AcessosPublicosIntencao.AsNoTracking()
            .SingleOrDefaultAsync(x => x.TokenHash == hash && x.ExpiraEmUtc > DateTime.UtcNow, ct);
        if (acesso is null) return null;
        var resposta = await checkout.PrepararCobrancaAsync(acesso.IntencaoVendaId,
            meio, DateTime.UtcNow.Date.AddDays(5), ct);
        var pedido = await db.IntencoesVenda.AsNoTracking()
            .SingleAsync(x => x.Id == acesso.IntencaoVendaId, ct);
        var url = EnderecoSeguro(resposta?.UrlFatura);
        // Reentrada pode trazer apenas ID de cobranca: recuperar URL via GET.
        if (url is null && resposta is not null)
        {
            var atual = await db.AsaasCobrancas.AsNoTracking()
                .SingleAsync(x => x.IntencaoVendaId == acesso.IntencaoVendaId, ct);
            var remoto = await asaas.BuscarCobrancaAsync(atual.ReferenciaExterna, ct);
            var cliente = await db.AsaasClientes.AsNoTracking()
                .SingleOrDefaultAsync(x => x.IntencaoVendaId == acesso.IntencaoVendaId, ct);
            if (remoto is not null && remoto.Id == atual.CobrancaAsaasId &&
                remoto.Valor == atual.Valor && remoto.ClienteId == cliente?.ClienteAsaasId)
                url = EnderecoSeguro(remoto.UrlFatura);
        }
        // Reutiliza a mesma consulta autenticada para instrucoes da cobranca ja existente.
        var situacao = await ConsultarAsync(token, ct);
        return situacao ?? new CheckoutPublicoSituacao(pedido.Status.ToString(), pedido.ValorTotal, url);
    }

    private static string? EnderecoSeguro(string? endereco)
    {
        if (!Uri.TryCreate(endereco, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || uri.Port != 443 ||
            uri.Host != "sandbox.asaas.com" || !string.IsNullOrEmpty(uri.UserInfo))
            return null;
        return uri.AbsoluteUri;
    }

    private static void ValidarDependentes(string json, int quantidade, string cpfTitular)
    {
        try
        {
            using var documento = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8 });
            if (documento.RootElement.ValueKind != JsonValueKind.Array ||
                documento.RootElement.GetArrayLength() != quantidade)
                throw new ArgumentException("Quantidade de dependentes divergente.");
            var documentos = new HashSet<string>(StringComparer.Ordinal) { cpfTitular };
            foreach (var item in documento.RootElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) throw new ArgumentException("Dependente invalido.");
                var nome = item.GetProperty("nome").GetString();
                var cpfInformado = item.GetProperty("cpf").GetString() ?? "";
                var cpf = new string(cpfInformado.Where(char.IsAsciiDigit).ToArray());
                var nascimento = item.GetProperty("nascimento").GetString();
                var parentesco = item.GetProperty("parentesco").GetString();
                if (string.IsNullOrWhiteSpace(nome) || nome.Length > 150 ||
                    !CpfValido(cpf) || !documentos.Add(cpf) ||
                    !DateTime.TryParseExact(nascimento, "yyyy-MM-dd",
                        System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.None, out var data) ||
                    data.Date > DateTime.UtcNow.Date || data.Date < DateTime.UtcNow.Date.AddYears(-120) ||
                    parentesco is not ("Filho(a)" or "Cônjuge" or "Pai/Mãe" or "Outro"))
                    throw new ArgumentException("Dependente com dados invalidos.");
            }
        }
        catch (JsonException) { throw new ArgumentException("Lista de dependentes invalida."); }
        catch (KeyNotFoundException) { throw new ArgumentException("Dependente incompleto."); }
        catch (InvalidOperationException) { throw new ArgumentException("Dependente incompleto."); }
    }

    private static bool CpfValido(string cpf)
    {
        if (cpf.Length != 11 || cpf.All(c => c == cpf[0])) return false;
        for (var digito = 9; digito <= 10; digito++)
        {
            var soma = 0;
            for (var i = 0; i < digito; i++) soma += (cpf[i] - '0') * (digito + 1 - i);
            if (cpf[digito] - '0' != soma * 10 % 11 % 10) return false;
        }
        return true;
    }
}
