using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SCMJF.Telefonia.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddHoldResumeCommands : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "HoldCommand",
                table: "Devices",
                type: "TEXT",
                maxLength: 50,
                nullable: false,
                defaultValue: "F_HOLD");

            migrationBuilder.AddColumn<string>(
                name: "ResumeCommand",
                table: "Devices",
                type: "TEXT",
                maxLength: 50,
                nullable: false,
                defaultValue: "F1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "HoldCommand",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "ResumeCommand",
                table: "Devices");
        }
    }
}
