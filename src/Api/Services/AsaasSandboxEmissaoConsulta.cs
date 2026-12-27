using Microsoft.Extensions.Configuration;

namespace PVHSAUDE.Api.Services;

/// <summary>Busca explicitamente completa e vinculada a conta/referencia. Ausencia nunca
/// prova falha de POST anterior; o orquestrador exige tentativa duravel antes do envio.</summary>
public sealed class AsaasSandboxEmissaoConsulta<T> where T : class
{
    public T? Encontrado { get; }
    public bool AusenciaCompleta => Encontrado is null;
    private readonly AsaasSandboxFinanceiroScope scope;
    private readonly string referencia;
    private readonly TimeProvider tempo;
    private readonly long inicio;
    private int consumido;

    internal AsaasSandboxEmissaoConsulta(T? encontrado,AsaasSandboxFinanceiroScope scope,string referencia,
        TimeProvider tempo,long inicio)
    {
        Encontrado=encontrado; this.scope=scope; this.referencia=referencia; this.tempo=tempo; this.inicio=inicio;
    }

    internal void ExigirVigente(IConfiguration config,AsaasSandboxFinanceiroScope esperado,string referenciaEsperada)
    {
        scope.ExigirMesmo(esperado);
        scope.RevalidarEmissao(config);
        var idade=tempo.GetElapsedTime(inicio);
        if (referencia != referenciaEsperada || idade < TimeSpan.Zero || idade > TimeSpan.FromSeconds(30))
            throw new InvalidOperationException("Consulta de emissao Sandbox divergente ou expirada.");
    }

    internal void ConsumirAusencia(IConfiguration config,AsaasSandboxFinanceiroScope esperado,string referenciaEsperada)
    {
        ExigirVigente(config,esperado,referenciaEsperada);
        if (!AusenciaCompleta || Interlocked.Exchange(ref consumido,1)!=0)
            throw new InvalidOperationException("Consulta nao autoriza novo envio Sandbox.");
    }
}