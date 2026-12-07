using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SCMJF.Telefonia.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddOracleServiceOrderSync : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "OracleIntegrationKey",
                table: "CallServiceRecords",
                type: "TEXT",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OracleOperatorUser",
                table: "CallServiceRecords",
                type: "TEXT",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "OracleServiceOrderId",
                table: "CallServiceRecords",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OracleSyncAttemptCount",
                table: "CallServiceRecords",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<long>(
                name: "OracleSyncAttemptedAtUtc",
                table: "CallServiceRecords",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OracleSyncError",
                table: "CallServiceRecords",
                type: "TEXT",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OracleSyncStatus",
                table: "CallServiceRecords",
                type: "TEXT",
                maxLength: 32,
                nullable: false,
                defaultValue: "NotRequested");

            migrationBuilder.AddColumn<long>(
                name: "OracleSyncedAtUtc",
                table: "CallServiceRecords",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_CallServiceRecords_OracleIntegrationKey",
                table: "CallServiceRecords",
                column: "OracleIntegrationKey");

            migrationBuilder.CreateIndex(
                name: "IX_CallServiceRecords_OracleSyncStatus",
                table: "CallServiceRecords",
                column: "OracleSyncStatus");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CallServiceRecords_OracleIntegrationKey",
                table: "CallServiceRecords");

            migrationBuilder.DropIndex(
                name: "IX_CallServiceRecords_OracleSyncStatus",
                table: "CallServiceRecords");

            migrationBuilder.DropColumn(
                name: "OracleIntegrationKey",
                table: "CallServiceRecords");

            migrationBuilder.DropColumn(
                name: "OracleOperatorUser",
                table: "CallServiceRecords");

            migrationBuilder.DropColumn(
                name: "OracleServiceOrderId",
                table: "CallServiceRecords");

            migrationBuilder.DropColumn(
                name: "OracleSyncAttemptCount",
                table: "CallServiceRecords");

            migrationBuilder.DropColumn(
                name: "OracleSyncAttemptedAtUtc",
                table: "CallServiceRecords");

            migrationBuilder.DropColumn(
                name: "OracleSyncError",
                table: "CallServiceRecords");

            migrationBuilder.DropColumn(
                name: "OracleSyncStatus",
                table: "CallServiceRecords");

            migrationBuilder.DropColumn(
                name: "OracleSyncedAtUtc",
                table: "CallServiceRecords");
        }
    }
}
