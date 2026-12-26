namespace PVHSAUDE.Api.Services;

/// <summary>
/// A entrega do webhook nao atesta recebimento ou conclusao de estorno:
/// a classificacao depende do status obtido por GET autenticado no Asaas.
/// </summary>
public static class AsaasEventoFinanceiroPolicy
{
    public static bool EventoSuportado(string tipoEvento) =>
        tipoEvento is "PAYMENT_RECEIVED" or "PAYMENT_CONFIRMED" or
            "PAYMENT_REFUNDED" or "PAYMENT_REFUND_IN_PROGRESS";

    public static bool Conciliavel(string tipoEvento, string? statusRemoto) => tipoEvento switch
    {
        "PAYMENT_CONFIRMED" => statusRemoto is "CONFIRMED" or "RECEIVED",
        "PAYMENT_RECEIVED" => statusRemoto == "RECEIVED",
        "PAYMENT_REFUNDED" => statusRemoto == "REFUNDED",
        "PAYMENT_REFUND_IN_PROGRESS" => statusRemoto is "REFUND_REQUESTED" or "REFUNDED",
        _ => false
    };

    public static bool PodeBaixar(string tipoEvento, string? statusRemoto) =>
        Conciliavel(tipoEvento, statusRemoto) &&
        (tipoEvento is "PAYMENT_CONFIRMED" or "PAYMENT_RECEIVED" ||
         statusRemoto == "REFUNDED");
}
