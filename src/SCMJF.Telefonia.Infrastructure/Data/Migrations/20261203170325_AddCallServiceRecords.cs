using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SCMJF.Telefonia.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCallServiceRecords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CallServiceRecords",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    CallId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Registration = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    Sector = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    AttendanceType = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    IpOrCode = table.Column<string>(type: "TEXT", maxLength: 120, nullable: true),
                    Report = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: false),
                    Service = table.Column<string>(type: "TEXT", maxLength: 240, nullable: false),
                    PerformedService = table.Column<string>(type: "TEXT", maxLength: 6000, nullable: false),
                    CreatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CallServiceRecords", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CallServiceRecords_Calls_CallId",
                        column: x => x.CallId,
                        principalTable: "Calls",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CallServiceRecords_CallId",
                table: "CallServiceRecords",
                column: "CallId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CallServiceRecords_Registration",
                table: "CallServiceRecords",
                column: "Registration");

            migrationBuilder.CreateIndex(
                name: "IX_CallServiceRecords_Sector",
                table: "CallServiceRecords",
                column: "Sector");

            migrationBuilder.CreateIndex(
                name: "IX_CallServiceRecords_Service",
                table: "CallServiceRecords",
                column: "Service");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CallServiceRecords");
        }
    }
}
