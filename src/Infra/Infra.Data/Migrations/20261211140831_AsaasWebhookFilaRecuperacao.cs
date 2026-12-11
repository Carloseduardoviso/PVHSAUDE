using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PVHSAUDE.Infra.Data.Migrations
{
    /// <inheritdoc />
    public partial class AsaasWebhookFilaRecuperacao : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_AsaasEventoFila_Estado",
                table: "AsaasEventoFila");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AsaasEventoFila_Lease",
                table: "AsaasEventoFila");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AsaasEventoFila_Estado",
                table: "AsaasEventoFila",
                sql: "[Estado] IN ('Pendente','Reservado','Concluido','FalhaDefinitiva')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AsaasEventoFila_Lease",
                table: "AsaasEventoFila",
                sql: "([Estado] = 'Pendente' AND [LeaseId] IS NULL AND [LeaseAteUtc] IS NULL) OR ([Estado] = 'Reservado' AND [LeaseId] IS NOT NULL AND [LeaseAteUtc] IS NOT NULL) OR ([Estado] IN ('Concluido','FalhaDefinitiva') AND [LeaseId] IS NULL AND [LeaseAteUtc] IS NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_AsaasEventoFila_Estado",
                table: "AsaasEventoFila");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AsaasEventoFila_Lease",
                table: "AsaasEventoFila");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AsaasEventoFila_Estado",
                table: "AsaasEventoFila",
                sql: "[Estado] IN ('Pendente','Reservado')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AsaasEventoFila_Lease",
                table: "AsaasEventoFila",
                sql: "([Estado] = 'Pendente' AND [LeaseId] IS NULL AND [LeaseAteUtc] IS NULL) OR ([Estado] = 'Reservado' AND [LeaseId] IS NOT NULL AND [LeaseAteUtc] IS NOT NULL)");
        }
    }
}
