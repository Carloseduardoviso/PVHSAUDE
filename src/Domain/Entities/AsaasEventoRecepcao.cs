namespace PVHSAUDE.Domain.Entities;

/// <summary>Inbox isolada: nenhum worker financeiro consome este registro automaticamente.</summary>
public sealed class AsaasEventoRecepcao
{
    public string EventoId { get; private set; } = "";
    public string AmbienteAsaas { get; private set; } = "Sandbox";
    public string Tipo { get; private set; } = "";
    public string Categoria { get; private set; } = "";
    public string PayloadHash { get; private set; } = "";
    public string PayloadCifrado { get; private set; } = "";
    public DateTime RecebidoEmUtc { get; private set; } = DateTime.UtcNow;
    public DateTime? ProcessadoEmUtc { get; private set; }
    private AsaasEventoRecepcao() { }
    public AsaasEventoRecepcao(string id, string tipo, string categoria, string hash, string cifrado)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Length > 150 ||
            string.IsNullOrWhiteSpace(tipo) || tipo.Length > 100 ||
            string.IsNullOrWhiteSpace(categoria) || categoria.Length > 40 ||
            hash.Length != 64 || !hash.All(Uri.IsHexDigit) ||
            string.IsNullOrWhiteSpace(cifrado) || cifrado.Length > 65000)
            throw new ArgumentException("Envelope de webhook invalido.");
        EventoId = id;
        Tipo = tipo;
        Categoria = categoria;
        PayloadHash = hash;
        PayloadCifrado = cifrado;
    }
}
