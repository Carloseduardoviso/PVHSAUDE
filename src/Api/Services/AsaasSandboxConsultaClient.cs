using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Infraestrutura SOMENTE DE CONSULTA para homologacao Asaas.
/// Nao cria clientes, cobrancas nem altera pagamentos locais.
/// </summary>
public sealed class AsaasSandboxConsultaClient(HttpClient http, IConfiguration configuration)
{

    public async Task<JsonDocument> ConsultarCobrancaAsync(string identificador, CancellationToken ct)
    {
        if (!configuration.GetValue<bool>("Asaas:Enabled") ||
            !string.Equals(configuration["Asaas:Environment"], "Sandbox", StringComparison.Ordinal))
            throw new InvalidOperationException("Consulta ao Asaas desabilitada ou fora do Sandbox.");

        var apiKey = AsaasApiRequestPolicy.ExigirChaveSandbox(configuration);

        if (string.IsNullOrWhiteSpace(identificador) || identificador.Length > 100 ||
            !identificador.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'))
            throw new ArgumentException("Identificador de cobranca invalido.", nameof(identificador));

        using var request = new HttpRequestMessage(HttpMethod.Get, AsaasApiRequestPolicy.CriarUri(AsaasEnvironmentPolicy.Sandbox, "payments/" + identificador));
        request.Headers.TryAddWithoutValidation("access_token", apiKey);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("PVHSAUDE", "1.0"));
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
    }
}
