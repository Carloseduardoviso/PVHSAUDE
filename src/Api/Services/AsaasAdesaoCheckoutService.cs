using System.Data;
using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Domain.Enuns;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Preparacao interna para pagamentos de adesao no Sandbox.
/// Nenhuma rota publica ou worker utiliza o servico nesta etapa.
/// </summary>
public sealed class AsaasAdesaoCheckoutService(
    Context db, AsaasSandboxOperacoesClient asaas,
    AsaasCobrancaReservaStore reservas, AsaasCobrancaOrquestrador orquestrador,
    IConfiguration config)
{
    private void VerificarSandbox()
    {
        if (!config.GetValue<bool>("Asaas:Enabled") ||
            !string.Equals(config["Asaas:Environment"], "Sandbox", StringComparison.Ordinal) ||
            !config.GetValue<bool>("Asaas:SandboxWritesEnabled") ||
            !config.GetValue<bool>("Asaas:SandboxCheckoutEnabled") ||
            !AsaasApiRequestPolicy.TemChaveSandbox(config))
            throw new InvalidOperationException("Checkout Asaas Sandbox indisponivel.");
    }

    public async Task<AsaasClienteResumo?> GarantirClienteAsync(Guid intencaoId, CancellationToken ct)
    {
        VerificarSandbox();
        if (intencaoId == Guid.Empty) throw new ArgumentException("Solicitacao invalida.", nameof(intencaoId));
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var recurso = "Asaas:ClienteAdesao:" + intencaoId.ToString("N");
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"DECLARE @resultado int; EXEC @resultado=sp_getapplock @Resource={recurso}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=10000; IF @resultado < 0 THROW 50018, 'Bloqueio cliente Asaas indisponivel.', 1;", ct);

        var intencao = await db.IntencoesVenda.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == intencaoId, ct)
            ?? throw new InvalidOperationException("Solicitacao de adesao inexistente.");
        if (intencao.Status != StatusIntencaoVenda.AguardandoPagamento)
            throw new InvalidOperationException("Adesao nao esta aguardando pagamento.");

        var cliente = await db.AsaasClientes.SingleOrDefaultAsync(x => x.IntencaoVendaId == intencaoId, ct);
        if (cliente is null)
        {
            cliente = new AsaasClienteVinculo(null, intencaoId);
            db.AsaasClientes.Add(cliente);
            await db.SaveChangesAsync(ct);
        }

        cliente.ExigirAmbiente(AsaasEnvironmentPolicy.Sandbox);
        if (cliente.ClienteAsaasId is not null)
        {
            await tx.CommitAsync(ct);
            return new AsaasClienteResumo(cliente.ClienteAsaasId,
                "pvh-cliente-" + cliente.Id.ToString("N"));
        }

        var primeiraTentativa = cliente.TentativaCriacaoEmUtc is null;
        if (primeiraTentativa)
        {
            cliente.PrepararCriacao();
            await db.SaveChangesAsync(ct); // Reserva exclusiva duravel antes de qualquer POST.
        }
        await tx.CommitAsync(ct);

        // Outra execucao em andamento (ou timeout anterior) jamais repete POST.
        // A consulta externa pode encontrar o cliente ja criado e permitir conciliacao.
        var encontrado = await asaas.BuscarClienteAsync(cliente.Id, ct);
        if (encontrado is null && !primeiraTentativa) return null;

        var resultado = encontrado ?? await asaas.CriarClienteAsync(cliente.Id,
            intencao.Nome, ApenasDigitos(intencao.Cpf), ct);

        await using var confirmacao = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"DECLARE @resultado int; EXEC @resultado=sp_getapplock @Resource={recurso}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=10000; IF @resultado < 0 THROW 50018, 'Bloqueio cliente Asaas indisponivel.', 1;", ct);
        var atual = await db.AsaasClientes.SingleAsync(x => x.Id == cliente.Id, ct);
        atual.ExigirAmbiente(AsaasEnvironmentPolicy.Sandbox);
        atual.VincularCliente(resultado.Id);
        await db.SaveChangesAsync(ct);
        await confirmacao.CommitAsync(ct);
        return resultado;
    }

    public async Task<AsaasCobrancaResumo?> PrepararCobrancaAsync(
        Guid intencaoId, string meio, DateTime vencimento, CancellationToken ct)
    {
        VerificarSandbox();
        if (meio is not ("PIX" or "BOLETO" or "CREDIT_CARD"))
            throw new ArgumentException("Meio de pagamento invalido.", nameof(meio));
        if (vencimento.Date < DateTime.UtcNow.Date || vencimento.Date > DateTime.UtcNow.Date.AddDays(30))
            throw new ArgumentOutOfRangeException(nameof(vencimento), "Vencimento fora da janela Sandbox.");

        var cliente = await GarantirClienteAsync(intencaoId, ct);
        if (cliente is null) return null; // Incerto; necessita reconciliacao, nunca novo POST.
        var intencao = await db.IntencoesVenda.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == intencaoId, ct)
            ?? throw new InvalidOperationException("Solicitacao inexistente.");
        if (intencao.Status != StatusIntencaoVenda.AguardandoPagamento)
            throw new InvalidOperationException("Solicitacao ja processada.");

        // A solicitacao e estavel para a mesma adesao. O servidor define valor e origem.
        var reservado = await reservas.ReservarAsync(intencaoId, null, intencaoId,
            intencao.ValorTotal, vencimento.Date, meio, ct);
        return await orquestrador.ProcessarAsync(reservado.SolicitacaoId, cliente.Id, ct);
    }

    private static string ApenasDigitos(string cpf) => new(cpf.Where(char.IsAsciiDigit).ToArray());
}
