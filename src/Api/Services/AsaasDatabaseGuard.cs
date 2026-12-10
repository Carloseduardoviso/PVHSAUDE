using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Verifica a identidade persistida do banco antes da migracao automatica
/// e antes de qualquer inicializacao dos servicos financeiros Asaas.
/// O registro SQL deve ser provisionado manualmente no banco autorizado.
/// </summary>
public static class AsaasDatabaseGuard
{
    public static bool Corresponde(string? bancoAmbiente, Guid bancoIdentidade, Guid bancoConta,
        string ambienteEsperado, Guid identidadeEsperada, Guid contaEsperada) =>
        bancoAmbiente == ambienteEsperado &&
        identidadeEsperada != Guid.Empty && contaEsperada != Guid.Empty &&
        bancoIdentidade == identidadeEsperada && bancoConta == contaEsperada;

    public static async Task VerificarAsync(IConfiguration config, CancellationToken ct = default)
    {
        if (!config.GetValue<bool>("Asaas:Enabled")) return;
        var ambiente = config["Asaas:Environment"] ??
            throw new InvalidOperationException("Ambiente Asaas ausente.");
        var chaveConta = ambiente == AsaasEnvironmentPolicy.Sandbox
            ? "Asaas:Sandbox:AccountIdentity"
            : "Asaas:Production:AccountIdentity";
        if (!Guid.TryParse(config["Asaas:DatabaseIdentity"], out var identidade) ||
            !Guid.TryParse(config[chaveConta], out var conta) ||
            identidade == Guid.Empty || conta == Guid.Empty)
            throw new InvalidOperationException("Identidades Asaas de banco e conta nao configuradas.");

        var connection = config.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connection))
            throw new InvalidOperationException("Banco Asaas nao configurado.");
        try
        {
            await using var sql = new SqlConnection(connection);
            await sql.OpenAsync(ct);
            await using var command = new SqlCommand(
                "SELECT [AmbienteAsaas], [DatabaseIdentity], [ContaAsaasIdentidade] FROM [dbo].[AsaasAmbienteBanco] WHERE [Id] = 1",
                sql) { CommandTimeout = 10 };
            await using var reader = await command.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct) ||
                !Corresponde(reader.GetString(0), reader.GetGuid(1), reader.GetGuid(2),
                    ambiente, identidade, conta))
                throw new InvalidOperationException("Banco Asaas nao corresponde a conta/ambiente autorizados.");
        }
        catch (SqlException)
        {
            // Nao registrar string de conexao, detalhes SQL ou dados cadastrais.
            throw new InvalidOperationException(
                "Identidade Asaas nao verificada no SQL. Provisionar banco isolado antes de habilitar.");
        }
    }
}
