using Microsoft.Extensions.Configuration;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Emissao supervisionada de parcelamento, sem rota publica ou worker.
/// Marcar resultado incerto no SQL antes do unico POST protege contra reenvios.
/// Os identificadores do grupo so sao vinculados apos conferencias independentes.
/// </summary>
public sealed class AsaasParcelamentoOrquestrador(
    AsaasCobrancaReservaStore reservas, AsaasSandboxOperacoesClient asaas,
    AsaasParcelasControleService ledger, IConfiguration config)
{
    public async Task<AsaasParcelamentoRemoto?> ProcessarAsync(
        Guid solicitacaoId, string clienteAsaasId, CancellationToken ct)
    {
        if (!AsaasParcelamentoEmissaoPolicy.EscritaLiberada(config))
            throw new InvalidOperationException("Parcelamento indisponivel fora do Sandbox autorizado.");
        if (string.IsNullOrWhiteSpace(clienteAsaasId) || clienteAsaasId.Length > 100 ||
            !clienteAsaasId.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'))
            throw new ArgumentException("Cliente do Asaas invalido.", nameof(clienteAsaasId));

        var (registro, primeiro) = await reservas.PrepararParcelamentoAsync(solicitacaoId, ct);
        if (registro.CobrancaAsaasId is not null || registro.ParcelamentoAsaasId is not null)
        {
            if (registro.CobrancaAsaasId is null || registro.ParcelamentoAsaasId is null)
                throw new InvalidOperationException("Vinculo parcial deve ser conciliado manualmente.");
            // Reentrada vinculada valida remotamente IDs e cliente, mas nunca faz POST.
            var vinculada = await asaas.BuscarParcelamentoAsync(registro.ReferenciaExterna, ct);
            if (vinculada is null ||
                vinculada.PrimeiroPagamentoId != registro.CobrancaAsaasId ||
                vinculada.ParcelamentoId != registro.ParcelamentoAsaasId ||
                vinculada.ClienteId != clienteAsaasId || vinculada.Meio != registro.Meio)
                throw new InvalidOperationException("Grupo previamente vinculado diverge do Asaas.");
            var parcelasVinculadas = await asaas.ConferirParcelamentoAsync(vinculada,
                registro.QuantidadeParcelas, registro.Valor, ct);
            // Recupera ledger apos interrupcao entre vinculo SQL e registro individual.
            await ledger.RegistrarGrupoConferidoAsync(registro.Id, parcelasVinculadas, ct);
            return vinculada;
        }

        // Conferencia da politica comercial no momento da emissao.
        // Mudanca na politica apos a reserva interrompe a operacao.
        var payload = AsaasParcelamentoEmissaoPolicy.Preparar(
            registro.ValorOriginal, registro.QuantidadeParcelas, registro.Meio,
            clienteAsaasId, registro.Vencimento, registro.ReferenciaExterna, config);
        if (payload.TotalValue != registro.Valor)
            throw new InvalidOperationException("Politica de precos alterada apos reserva: conciliacao manual.");

        // GET antes de todo POST. Resultado remoto deve ter grupo unico.
        var remoto = await asaas.BuscarParcelamentoAsync(registro.ReferenciaExterna, ct);
        if (remoto is null)
        {
            if (!primeiro)
                return null; // Timeout ou resposta inconclusiva: nunca repetir POST.
            remoto = await asaas.CriarParcelamentoAsync(payload, ct);
        }

        if (remoto.ClienteId != clienteAsaasId || remoto.Meio != registro.Meio ||
            remoto.ReferenciaExterna != registro.ReferenciaExterna)
            throw new InvalidOperationException("Parcelamento nao corresponde ao cliente ou reserva.");
        var parcelasConferidas = await asaas.ConferirParcelamentoAsync(remoto,
            registro.QuantidadeParcelas, registro.Valor, ct);
        await reservas.VincularParcelamentoAsync(solicitacaoId,
            remoto.PrimeiroPagamentoId, remoto.ParcelamentoId, ct);
        await ledger.RegistrarGrupoConferidoAsync(registro.Id, parcelasConferidas, ct);
        return remoto;
    }
}
