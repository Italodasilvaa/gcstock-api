using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GCStock.Infra.Database.Migrations
{
    /// <inheritdoc />
    public partial class AddCashRegisterPoints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CashRegisterSessions_OneOpenPerCompany",
                table: "CashRegisterSessions");

            migrationBuilder.AddColumn<Guid>(
                name: "CashRegisterSessionId",
                table: "SaleReturns",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CancelCashRegisterSessionId",
                table: "SaleRecords",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CashRegisterSessionId",
                table: "SaleRecords",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CashRegisterId",
                table: "CashRegisterSessions",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "ClosedById",
                table: "CashRegisterSessions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "OpenedById",
                table: "CashRegisterSessions",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.CreateTable(
                name: "CashRegisters",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CashRegisters", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CashRegisters_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            // Turnos já existentes (de antes dos caixas por gaveta) passam para o "Caixa 1" da empresa.
            migrationBuilder.Sql("""
                INSERT INTO "CashRegisters" ("Id", "CompanyId", "Name", "Active", "CreatedAt")
                SELECT gen_random_uuid(), "CompanyId", 'Caixa 1', true, now()
                FROM "CashRegisterSessions"
                GROUP BY "CompanyId";

                UPDATE "CashRegisterSessions" s
                SET "CashRegisterId" = c."Id"
                FROM "CashRegisters" c
                WHERE c."CompanyId" = s."CompanyId";
                """);

            migrationBuilder.CreateIndex(
                name: "IX_SaleReturns_CashRegisterSessionId",
                table: "SaleReturns",
                column: "CashRegisterSessionId");

            migrationBuilder.CreateIndex(
                name: "IX_SaleRecords_CancelCashRegisterSessionId",
                table: "SaleRecords",
                column: "CancelCashRegisterSessionId");

            migrationBuilder.CreateIndex(
                name: "IX_SaleRecords_CashRegisterSessionId",
                table: "SaleRecords",
                column: "CashRegisterSessionId");

            migrationBuilder.CreateIndex(
                name: "IX_CashRegisterSessions_OneOpenPerRegister",
                table: "CashRegisterSessions",
                column: "CashRegisterId",
                unique: true,
                filter: "\"Status\" = 'aberto'");

            migrationBuilder.CreateIndex(
                name: "IX_CashRegisters_CompanyId",
                table: "CashRegisters",
                column: "CompanyId");

            migrationBuilder.AddForeignKey(
                name: "FK_CashRegisterSessions_CashRegisters_CashRegisterId",
                table: "CashRegisterSessions",
                column: "CashRegisterId",
                principalTable: "CashRegisters",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CashRegisterSessions_CashRegisters_CashRegisterId",
                table: "CashRegisterSessions");

            migrationBuilder.DropTable(
                name: "CashRegisters");

            migrationBuilder.DropIndex(
                name: "IX_SaleReturns_CashRegisterSessionId",
                table: "SaleReturns");

            migrationBuilder.DropIndex(
                name: "IX_SaleRecords_CancelCashRegisterSessionId",
                table: "SaleRecords");

            migrationBuilder.DropIndex(
                name: "IX_SaleRecords_CashRegisterSessionId",
                table: "SaleRecords");

            migrationBuilder.DropIndex(
                name: "IX_CashRegisterSessions_OneOpenPerRegister",
                table: "CashRegisterSessions");

            migrationBuilder.DropColumn(
                name: "CashRegisterSessionId",
                table: "SaleReturns");

            migrationBuilder.DropColumn(
                name: "CancelCashRegisterSessionId",
                table: "SaleRecords");

            migrationBuilder.DropColumn(
                name: "CashRegisterSessionId",
                table: "SaleRecords");

            migrationBuilder.DropColumn(
                name: "CashRegisterId",
                table: "CashRegisterSessions");

            migrationBuilder.DropColumn(
                name: "ClosedById",
                table: "CashRegisterSessions");

            migrationBuilder.DropColumn(
                name: "OpenedById",
                table: "CashRegisterSessions");

            migrationBuilder.CreateIndex(
                name: "IX_CashRegisterSessions_OneOpenPerCompany",
                table: "CashRegisterSessions",
                column: "CompanyId",
                unique: true,
                filter: "\"Status\" = 'aberto'");
        }
    }
}
