namespace PVHSAUDE.Domain.Entities;

/// <summary>Mapeia um unico responsavel financeiro a um cliente do Asaas.</summary>
public sealed class AsaasClienteVinculo
{
    // Registro legado pertence apenas ao Sandbox; nao converter automaticamente em producao.
    public string AmbienteAsaas { get; private set; } = "Sandbox";
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid? BeneficiarioId { get; private set; }
    public Guid? IntencaoVendaId { get; private set; }
    public string? ClienteAsaasId { get; private set; }
    public DateTime CriadoEmUtc { get; private set; } = DateTime.UtcNow;
    public DateTime? SincronizadoEmUtc { get; private set; }
    // Reservar a tentativa antes de qualquer POST evita repeticao apos timeout.
    public DateTime? TentativaCriacaoEmUtc { get; private set; }

    public void ExigirAmbiente(string ambiente)
    {
        if (!string.Equals(AmbienteAsaas, ambiente, StringComparison.Ordinal))
            throw new InvalidOperationException("Cliente Asaas pertence a outro ambiente.");
    }

    public void PrepararCriacao()
    {
        if (ClienteAsaasId is not null || TentativaCriacaoEmUtc.HasValue)
            throw new InvalidOperationException("Cliente exige reconciliacao antes de nova tentativa.");
        TentativaCriacaoEmUtc = DateTime.UtcNow;
    }

    private AsaasClienteVinculo() { }

    public AsaasClienteVinculo(Guid? beneficiarioId, Guid? intencaoVendaId)
    {
        if ((beneficiarioId.HasValue && beneficiarioId != Guid.Empty) ==
            (intencaoVendaId.HasValue && intencaoVendaId != Guid.Empty))
            throw new ArgumentException("Informe apenas um responsavel financeiro valido.");
        BeneficiarioId = beneficiarioId;
        IntencaoVendaId = intencaoVendaId;
    }

    /// <summary>Cria somente um novo vinculo; nunca converte registros existentes.</summary>
    public static AsaasClienteVinculo CriarParaAmbiente(string ambiente,
        Guid? beneficiarioId, Guid? intencaoVendaId)
    {
        if (ambiente is not ("Sandbox" or "Production"))
            throw new ArgumentException("Ambiente Asaas invalido.", nameof(ambiente));
        return new AsaasClienteVinculo(beneficiarioId, intencaoVendaId) { AmbienteAsaas = ambiente };
    }

    public void VincularCliente(string clienteAsaasId)
    {
        if (string.IsNullOrWhiteSpace(clienteAsaasId) || clienteAsaasId.Length > 100)
            throw new ArgumentException("Identificador do Asaas invalido.", nameof(clienteAsaasId));
        if (ClienteAsaasId is not null && ClienteAsaasId != clienteAsaasId)
            throw new InvalidOperationException("Cliente Asaas ja vinculado. Exige reconciliacao.");
        ClienteAsaasId = clienteAsaasId.Trim();
        SincronizadoEmUtc = DateTime.UtcNow;
    }
}
