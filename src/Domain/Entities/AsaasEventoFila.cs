namespace PVHSAUDE.Domain.Entities;

/// <summary>
/// Fila duravel de eventos autenticados do Sandbox. Nao executa efeitos financeiros.
/// Reservas expiradas exigem tratamento na etapa separada de reprocessamento.
/// </summary>
public sealed class AsaasEventoFila
{
    public const string Pendente = "Pendente";
    public const string Reservado = "Reservado";
    public const string Concluido = "Concluido";
    public const string FalhaDefinitiva = "FalhaDefinitiva";
    public string EventoId { get; private set; } = "";
    public string AmbienteAsaas { get; private set; } = "Sandbox";
    public string Estado { get; private set; } = Pendente;
    public int Tentativas { get; private set; }
    public Guid? LeaseId { get; private set; }
    public DateTime? LeaseAteUtc { get; private set; }
    public DateTime EnfileiradoEmUtc { get; private set; } = DateTime.UtcNow;
    public DateTime AtualizadoEmUtc { get; private set; } = DateTime.UtcNow;

    private AsaasEventoFila() { }
    public AsaasEventoFila(string eventoId)
    {
        if (string.IsNullOrWhiteSpace(eventoId) || eventoId.Length > 150)
            throw new ArgumentException("Evento de fila invalido.", nameof(eventoId));
        EventoId = eventoId;
    }
}
