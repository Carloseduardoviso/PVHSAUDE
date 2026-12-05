namespace PVHSAUDE.Domain.Entities;

/// <summary>Mapeia um unico responsavel financeiro a um cliente do Asaas.</summary>
public sealed class AsaasClienteVinculo
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid? BeneficiarioId { get; private set; }
    public Guid? IntencaoVendaId { get; private set; }
    public string? ClienteAsaasId { get; private set; }
    public DateTime CriadoEmUtc { get; private set; } = DateTime.UtcNow;
    public DateTime? SincronizadoEmUtc { get; private set; }

    private AsaasClienteVinculo() { }

    public AsaasClienteVinculo(Guid? beneficiarioId, Guid? intencaoVendaId)
    {
        if ((beneficiarioId.HasValue && beneficiarioId != Guid.Empty) ==
            (intencaoVendaId.HasValue && intencaoVendaId != Guid.Empty))
            throw new ArgumentException("Informe apenas um responsavel financeiro valido.");
        BeneficiarioId = beneficiarioId;
        IntencaoVendaId = intencaoVendaId;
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
