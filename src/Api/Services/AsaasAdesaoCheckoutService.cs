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
        var scope = AsaasSandboxFinanceiroScope.ExigirEmissao(config);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var recurso = "Asaas:ClienteAdesao:" + intencaoId.ToString("N");
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"DECLARE @resultado int; EXEC @resultado=sp_getapplock @Resource={recurso}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=10000; IF @resultado < 0 THROW 50018, 'Bloqueio cliente Asaas indisponivel.', 1;", ct);

        await scope.VerificarBancoAsync(db, ct);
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

        await db.Entry(cliente).ReloadAsync(ct);
        if (db.Entry(cliente).State == EntityState.Detached)
            throw new InvalidOperationException("Vinculo cliente removido.");
        cliente.ExigirAmbiente(AsaasEnvironmentPolicy.Sandbox);
        scope.RevalidarEmissao(config);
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
        var idCliente=cliente.Id;
        var tentativa=cliente.TentativaCriacaoEmUtc;
        scope.RevalidarEmissao(config);
        await tx.CommitAsync(ct);

        // Ausencia explicita somente antes da primeira tentativa persistida.
        var consulta=await asaas.BuscarClienteParaEmissaoAsync(idCliente,ct);
        var resultado=consulta.Encontrado;
        if (resultado is null && !primeiraTentativa) return null;
        if (resultado is null)
        {
            await using var preflight=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"DECLARE @resultado int; EXEC @resultado=sp_getapplock @Resource={recurso}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=10000; IF @resultado < 0 THROW 50018, 'Bloqueio cliente Asaas indisponivel.', 1;",ct);
            await scope.VerificarBancoAsync(db,ct);
            consulta.ExigirVigente(config,scope,"pvh-cliente-"+idCliente.ToString("N"));
            var antes=await db.AsaasClientes.AsNoTracking().SingleAsync(x=>x.Id==idCliente,ct);
            var pedido=await db.IntencoesVenda.AsNoTracking().SingleAsync(x=>x.Id==intencaoId,ct);
            if (antes.AmbienteAsaas!=AsaasEnvironmentPolicy.Sandbox || antes.IntencaoVendaId!=intencaoId ||
                antes.BeneficiarioId is not null || antes.ClienteAsaasId is not null ||
                antes.TentativaCriacaoEmUtc!=tentativa || pedido.Status!=StatusIntencaoVenda.AguardandoPagamento ||
                pedido.Nome!=intencao.Nome || pedido.Cpf!=intencao.Cpf)
                throw new InvalidOperationException("Vinculo ou pagador alterado; nao emitir.");
            VerificarSandbox();
            await preflight.CommitAsync(ct);
            // Nao manter transacao durante a chamada externa.
        }
        if (resultado is null)
            resultado=await asaas.CriarClienteParaEmissaoAsync(idCliente,intencao.Nome,ApenasDigitos(intencao.Cpf),consulta,ct);

        await using var confirmacao=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"DECLARE @resultado int; EXEC @resultado=sp_getapplock @Resource={recurso}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=10000; IF @resultado < 0 THROW 50018, 'Bloqueio cliente Asaas indisponivel.', 1;",ct);
        await scope.VerificarBancoAsync(db,ct);
        consulta.ExigirVigente(config,scope,"pvh-cliente-"+idCliente.ToString("N"));
        var atual=await db.AsaasClientes.SingleAsync(x=>x.Id==idCliente,ct);
        await db.Entry(atual).ReloadAsync(ct);
        if (db.Entry(atual).State==EntityState.Detached || atual.AmbienteAsaas!=AsaasEnvironmentPolicy.Sandbox ||
            atual.IntencaoVendaId!=intencaoId || atual.BeneficiarioId is not null ||
            atual.TentativaCriacaoEmUtc!=tentativa || resultado.ReferenciaExterna!="pvh-cliente-"+idCliente.ToString("N"))
            throw new InvalidOperationException("Vinculo de cliente alterado durante emissao.");
        if (atual.ClienteAsaasId==resultado.Id)
        {
            await confirmacao.CommitAsync(ct);
            return resultado;
        }
        if (atual.ClienteAsaasId is not null ||
            await db.AsaasClientes.AnyAsync(x=>x.Id!=idCliente && x.ClienteAsaasId==resultado.Id,ct))
            throw new InvalidOperationException("Cliente remoto ja vinculado.");
        var pedidoFinal=await db.IntencoesVenda.AsNoTracking().SingleAsync(x=>x.Id==intencaoId,ct);
        if (pedidoFinal.Status!=StatusIntencaoVenda.AguardandoPagamento || pedidoFinal.Nome!=intencao.Nome || pedidoFinal.Cpf!=intencao.Cpf)
            throw new InvalidOperationException("Pagador alterado durante emissao.");
        VerificarSandbox();
        try
        {
            atual.VincularCliente(resultado.Id);
            await db.SaveChangesAsync(ct);
            consulta.ExigirVigente(config,scope,resultado.ReferenciaExterna);
            VerificarSandbox();
            await confirmacao.CommitAsync(ct);
            return resultado;
        }
        catch { db.Entry(atual).State=EntityState.Detached; throw; }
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
