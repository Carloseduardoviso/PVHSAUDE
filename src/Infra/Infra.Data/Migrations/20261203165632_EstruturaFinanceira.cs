using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PVHSAUDE.Infra.Data.Migrations
{
    /// <inheritdoc />
    public partial class EstruturaFinanceira : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Contrato",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Numero = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    BeneficiarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlanoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Valor = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Periodicidade = table.Column<int>(type: "int", nullable: false),
                    DataContratacao = table.Column<DateTime>(type: "date", nullable: false),
                    DataCancelamento = table.Column<DateTime>(type: "date", nullable: true),
                    PrimeiroVencimento = table.Column<DateTime>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Contrato", x => x.Id);
                    table.CheckConstraint("CK_Contrato_Datas", "[PrimeiroVencimento] >= [DataContratacao] AND ([DataCancelamento] IS NULL OR [DataCancelamento] >= [DataContratacao])");
                    table.CheckConstraint("CK_Contrato_Periodicidade", "[Periodicidade] IN (0,1,2,3)");
                    table.CheckConstraint("CK_Contrato_Valor", "[Valor] >= 0");
                    table.ForeignKey(
                        name: "FK_Contrato_Beneficiario_BeneficiarioId",
                        column: x => x.BeneficiarioId,
                        principalTable: "Beneficiario",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Contrato_Plano_PlanoId",
                        column: x => x.PlanoId,
                        principalTable: "Plano",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Mensalidade",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ContratoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    NumeroParcela = table.Column<int>(type: "int", nullable: false),
                    Competencia = table.Column<DateTime>(type: "date", nullable: false),
                    DataVencimento = table.Column<DateTime>(type: "date", nullable: false),
                    Valor = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    DataCancelamento = table.Column<DateTime>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Mensalidade", x => x.Id);
                    table.CheckConstraint("CK_Mensalidade_Competencia", "DAY([Competencia]) = 1 AND YEAR([Competencia]) = YEAR([DataVencimento]) AND MONTH([Competencia]) = MONTH([DataVencimento])");
                    table.CheckConstraint("CK_Mensalidade_Parcela", "[NumeroParcela] >= 1");
                    table.CheckConstraint("CK_Mensalidade_Valor", "[Valor] >= 0");
                    table.ForeignKey(
                        name: "FK_Mensalidade_Contrato_ContratoId",
                        column: x => x.ContratoId,
                        principalTable: "Contrato",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Pagamento",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MensalidadeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Valor = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    DataPagamento = table.Column<DateTime>(type: "date", nullable: false),
                    FormaPagamento = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Observacao = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RegistradoPorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RegistradoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EstornadoEmUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    EstornadoPorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    MotivoEstorno = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Pagamento", x => x.Id);
                    table.CheckConstraint("CK_Pagamento_Estorno", "([EstornadoEmUtc] IS NULL AND [EstornadoPorId] IS NULL AND [MotivoEstorno] IS NULL) OR ([EstornadoEmUtc] IS NOT NULL AND [EstornadoPorId] IS NOT NULL AND [MotivoEstorno] IS NOT NULL AND [EstornadoEmUtc] >= [RegistradoEmUtc])");
                    table.CheckConstraint("CK_Pagamento_Valor", "[Valor] > 0");
                    table.ForeignKey(
                        name: "FK_Pagamento_Mensalidade_MensalidadeId",
                        column: x => x.MensalidadeId,
                        principalTable: "Mensalidade",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Pagamento_Usuario_EstornadoPorId",
                        column: x => x.EstornadoPorId,
                        principalTable: "Usuario",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Pagamento_Usuario_RegistradoPorId",
                        column: x => x.RegistradoPorId,
                        principalTable: "Usuario",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Contrato_BeneficiarioId",
                table: "Contrato",
                column: "BeneficiarioId");

            migrationBuilder.CreateIndex(
                name: "IX_Contrato_Numero",
                table: "Contrato",
                column: "Numero",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Contrato_PlanoId",
                table: "Contrato",
                column: "PlanoId");

            migrationBuilder.CreateIndex(
                name: "IX_Mensalidade_ContratoId_Competencia",
                table: "Mensalidade",
                columns: new[] { "ContratoId", "Competencia" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Mensalidade_ContratoId_NumeroParcela",
                table: "Mensalidade",
                columns: new[] { "ContratoId", "NumeroParcela" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Mensalidade_DataVencimento",
                table: "Mensalidade",
                column: "DataVencimento");

            migrationBuilder.CreateIndex(
                name: "IX_Pagamento_DataPagamento",
                table: "Pagamento",
                column: "DataPagamento");

            migrationBuilder.CreateIndex(
                name: "IX_Pagamento_EstornadoPorId",
                table: "Pagamento",
                column: "EstornadoPorId");

            migrationBuilder.CreateIndex(
                name: "IX_Pagamento_MensalidadeId",
                table: "Pagamento",
                column: "MensalidadeId");

            migrationBuilder.CreateIndex(
                name: "IX_Pagamento_RegistradoPorId",
                table: "Pagamento",
                column: "RegistradoPorId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Pagamento");

            migrationBuilder.DropTable(
                name: "Mensalidade");

            migrationBuilder.DropTable(
                name: "Contrato");
        }
    }
}
