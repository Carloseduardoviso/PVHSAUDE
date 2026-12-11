using Microsoft.Extensions.Configuration;

namespace PVHSAUDE.Api.Services;

/// <summary>
/// Um banco Asaas ativo nao pode receber migrations automaticas no startup.
/// O esquema deve ser migrado sob janela e aprovacao separadas, com backup.
/// </summary>
public static class AsaasMigrationGate
{
    public static bool PodeMigrarAutomaticamente(IConfiguration configuracao)
    {
        // Nunca migrar automaticamente no ambiente de producao, mesmo desabilitado.
        if (configuracao["Asaas:Environment"] == AsaasEnvironmentPolicy.Production)
            return false;
        if (configuracao.GetValue<bool>("Asaas:Enabled"))
        {
            if (configuracao.GetValue<bool>("Asaas:AllowAutomaticMigrations"))
                throw new InvalidOperationException(
                    "Asaas ativo: migrations devem ser aplicadas fora do startup, com aprovacao.");
            return false;
        }

        // Permite iniciar o portal sem tocar no banco durante manutencao local,
        // somente quando explicitamente configurado. O padrao legado continua igual.
        return configuracao.GetValue<bool?>("Database:AutoMigrateOnStartup") != false;
    }
}
