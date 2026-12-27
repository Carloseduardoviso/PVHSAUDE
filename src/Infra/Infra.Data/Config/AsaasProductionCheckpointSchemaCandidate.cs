namespace Infra.Data.Config;

/// <summary>Alias to the immutable V1 migration SQL for isolated rehearsal.</summary>
public static class AsaasProductionCheckpointSchemaCandidate
{
    public const string CreateTable = AsaasProductionCheckpointSchemaV1.CreateTable;
    public const string ProtectHistory = AsaasProductionCheckpointSchemaV1.ProtectHistory;
    public const string CreateProcedure = AsaasProductionCheckpointSchemaV1.CreateProcedure;
    public const string Down = AsaasProductionCheckpointSchemaV1.Down;
}