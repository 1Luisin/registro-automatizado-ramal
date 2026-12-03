using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SCMJF.Telefonia.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class FixT23GResumeCommand : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE "Devices"
                SET "ResumeCommand" = 'L1'
                WHERE "ResumeCommand" = 'F1'
                  AND UPPER(COALESCE("Model", '')) LIKE '%T23G%';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE "Devices"
                SET "ResumeCommand" = 'F1'
                WHERE "ResumeCommand" = 'L1'
                  AND UPPER(COALESCE("Model", '')) LIKE '%T23G%';
                """);
        }
    }
}
