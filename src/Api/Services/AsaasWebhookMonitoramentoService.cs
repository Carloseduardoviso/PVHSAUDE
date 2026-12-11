using Infra.Data.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PVHSAUDE.Domain.Entities;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Somente leitura dos metadados operacionais da inbox Sandbox.
/// Nunca retorna payload cifrado, token de lease, chave ou dados do pagador.
/// </summary>
public sealed class AsaasWebhookMonitoramentoService(Context db, IConfiguration cfg,
    AsaasWebhookRecepcaoGenerica inbox)
{
    public bool Habilitado => inbox.Habilitado &&
        cfg.GetValue<bool>("Asaas:Sandbox:AdminWebhookReviewEnabled") &&
        cfg.GetValue<bool>("Asaas:Sandbox:WebhookMonitoringEnabled");

    public async Task<AsaasWebhookMonitoramentoVm> ConsultarAsync(
        string? estado, int pagina, CancellationToken ct)
    {
        if (!Habilitado)
            throw new InvalidOperationException("Monitoramento de webhooks desabilitado.");
        if (pagina is < 1 or > 1000 ||
            (estado is not null && estado is not ("Pendente" or "Reservado"
                or "Concluido" or "FalhaDefinitiva")))
            throw new ArgumentException("Filtro de monitoramento invalido.");

        var baseFila = db.AsaasEventosFila.AsNoTracking()
            .Where(x => x.AmbienteAsaas == "Sandbox");
        var totais = await baseFila.GroupBy(x => x.Estado)
            .Select(g => new { Estado = g.Key, Total = g.Count() })
            .ToListAsync(ct);
        var totalAuditados = await db.AsaasWebhookDecisoesAuditoria.AsNoTracking()
            .CountAsync(x => x.AmbienteAsaas == "Sandbox", ct);
        var atrasados = await baseFila.CountAsync(x =>
            x.Estado == AsaasEventoFila.Reservado &&
            x.LeaseAteUtc <= DateTime.UtcNow, ct);
        var filtro = estado is null ? baseFila : baseFila.Where(x => x.Estado == estado);
        var dados = await (
            from fila in filtro
            join recepcao in db.AsaasEventosRecepcao.AsNoTracking()
                on fila.EventoId equals recepcao.EventoId
            where recepcao.AmbienteAsaas == "Sandbox"
            join audit in db.AsaasWebhookDecisoesAuditoria.AsNoTracking()
                on fila.EventoId equals audit.EventoId into grupoAudit
            from audit in grupoAudit.DefaultIfEmpty()
            orderby fila.EnfileiradoEmUtc descending, fila.EventoId
            select new AsaasWebhookMonitoramentoItemVm(
                fila.EventoId, recepcao.Tipo, recepcao.Categoria,
                fila.Estado, fila.Tentativas, fila.EnfileiradoEmUtc,
                fila.AtualizadoEmUtc,
                audit == null ? null : audit.Decisao,
                audit == null ? null : (DateTime?)audit.RegistradoEmUtc))
            .Skip((pagina - 1) * 20).Take(21).ToListAsync(ct);
        return new(
            totais.Where(x => x.Estado == "Pendente").Sum(x => x.Total),
            totais.Where(x => x.Estado == "Reservado").Sum(x => x.Total),
            totais.Where(x => x.Estado == "Concluido").Sum(x => x.Total),
            totais.Where(x => x.Estado == "FalhaDefinitiva").Sum(x => x.Total),
            atrasados, totalAuditados, estado, pagina, dados.Count > 20,
            dados.Take(20).ToArray());
    }
}

public sealed record AsaasWebhookMonitoramentoItemVm(
    string EventoId, string Tipo, string Categoria, string Estado,
    int Tentativas, DateTime EnfileiradoEmUtc, DateTime AtualizadoEmUtc,
    string? Decisao, DateTime? DecididoEmUtc);

public sealed record AsaasWebhookMonitoramentoVm(
    int Pendentes, int Reservados, int Concluidos, int FalhasDefinitivas,
    int ReservasVencidas, int Auditados, string? Estado, int Pagina,
    bool TemProximaPagina, IReadOnlyList<AsaasWebhookMonitoramentoItemVm> Eventos);
