using Microsoft.EntityFrameworkCore.Migrations;
using Infra.Data.Config;

#nullable disable

namespace PVHSAUDE.Infra.Data.Migrations;

/// <summary>Additive SQL-managed checkpoint schema. No seed, role grants or runtime enablement.</summary>
public partial class AsaasProductionCheckpointHistorico : Migration
{
    // Each CREATE PROCEDURE/TRIGGER must be its own batch, including in idempotent scripts.
    private static string Batch(string sql) => "EXEC(N'" + sql.Replace("'", "''") + "');";

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(Batch(AsaasProductionCheckpointSchemaV1.CreateTable));
        migrationBuilder.Sql(Batch(AsaasProductionCheckpointSchemaV1.ProtectHistory));
        migrationBuilder.Sql(Batch(AsaasProductionCheckpointSchemaV1.CreateProcedure));
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql(Batch(AsaasProductionCheckpointSchemaV1.Down));
}