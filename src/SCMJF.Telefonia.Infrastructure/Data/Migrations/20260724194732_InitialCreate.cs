using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SCMJF.Telefonia.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Contacts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Extension = table.Column<string>(type: "TEXT", maxLength: 160, nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    Department = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    Notes = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Contacts", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Devices",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 160, nullable: false),
                    MacAddress = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    IpAddress = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    LocalExtension = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    Model = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    Firmware = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    LastSeenUtc = table.Column<long>(type: "INTEGER", nullable: true),
                    RegistrationStatus = table.Column<int>(type: "INTEGER", nullable: false),
                    IsEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    AllowedSourceIp = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    AnswerCommand = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    RejectCommand = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    EndCommand = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    SpeakerCommand = table.Column<string>(type: "TEXT", nullable: false),
                    OkCommand = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Devices", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Calls",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    DeviceId = table.Column<Guid>(type: "TEXT", nullable: false),
                    CallId = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                    CorrelationOccurrence = table.Column<int>(type: "INTEGER", nullable: false),
                    Direction = table.Column<int>(type: "INTEGER", nullable: false),
                    Status = table.Column<int>(type: "INTEGER", nullable: false),
                    LocalExtension = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    RemoteExtension = table.Column<string>(type: "TEXT", maxLength: 160, nullable: true),
                    DisplayedRemoteName = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true),
                    CallerIdRaw = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    LocalUriRaw = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                    RemoteUriRaw = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                    StartedAtUtc = table.Column<long>(type: "INTEGER", nullable: true),
                    EstablishedAtUtc = table.Column<long>(type: "INTEGER", nullable: true),
                    TerminatedAtUtc = table.Column<long>(type: "INTEGER", nullable: true),
                    RingDurationSeconds = table.Column<long>(type: "INTEGER", nullable: false),
                    ConnectedDurationSeconds = table.Column<long>(type: "INTEGER", nullable: false),
                    HoldDurationSeconds = table.Column<long>(type: "INTEGER", nullable: false),
                    TalkDurationSeconds = table.Column<long>(type: "INTEGER", nullable: false),
                    TotalDurationSeconds = table.Column<long>(type: "INTEGER", nullable: false),
                    WasTransferred = table.Column<bool>(type: "INTEGER", nullable: false),
                    TransferType = table.Column<int>(type: "INTEGER", nullable: false),
                    LastEventAtUtc = table.Column<long>(type: "INTEGER", nullable: true),
                    CreatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Calls", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Calls_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CommandAudit",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    DeviceId = table.Column<Guid>(type: "TEXT", nullable: false),
                    CallId = table.Column<Guid>(type: "TEXT", nullable: true),
                    CommandType = table.Column<int>(type: "INTEGER", nullable: false),
                    CommandValue = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    RequestedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    CompletedAtUtc = table.Column<long>(type: "INTEGER", nullable: true),
                    HttpStatusCode = table.Column<int>(type: "INTEGER", nullable: true),
                    Result = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    ErrorMessageSanitized = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CommandAudit", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CommandAudit_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RawEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    DeviceId = table.Column<Guid>(type: "TEXT", nullable: true),
                    EventType = table.Column<int>(type: "INTEGER", nullable: false),
                    RawEventName = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    CallId = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                    RemoteIp = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    QueryString = table.Column<string>(type: "TEXT", nullable: false),
                    ParametersJson = table.Column<string>(type: "TEXT", nullable: false),
                    ReceivedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    ProcessedAtUtc = table.Column<long>(type: "INTEGER", nullable: true),
                    ProcessingStatus = table.Column<int>(type: "INTEGER", nullable: false),
                    ProcessingError = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RawEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RawEvents_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "HoldIntervals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    CallId = table.Column<Guid>(type: "TEXT", nullable: false),
                    StartedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    EndedAtUtc = table.Column<long>(type: "INTEGER", nullable: true),
                    DurationSeconds = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HoldIntervals", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HoldIntervals_Calls_CallId",
                        column: x => x.CallId,
                        principalTable: "Calls",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Calls_CallId",
                table: "Calls",
                column: "CallId");

            migrationBuilder.CreateIndex(
                name: "IX_Calls_DeviceId_CallId_CorrelationOccurrence",
                table: "Calls",
                columns: new[] { "DeviceId", "CallId", "CorrelationOccurrence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Calls_Direction",
                table: "Calls",
                column: "Direction");

            migrationBuilder.CreateIndex(
                name: "IX_Calls_LocalExtension",
                table: "Calls",
                column: "LocalExtension");

            migrationBuilder.CreateIndex(
                name: "IX_Calls_RemoteExtension",
                table: "Calls",
                column: "RemoteExtension");

            migrationBuilder.CreateIndex(
                name: "IX_Calls_StartedAtUtc",
                table: "Calls",
                column: "StartedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_Calls_Status",
                table: "Calls",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_CommandAudit_CallId",
                table: "CommandAudit",
                column: "CallId");

            migrationBuilder.CreateIndex(
                name: "IX_CommandAudit_DeviceId",
                table: "CommandAudit",
                column: "DeviceId");

            migrationBuilder.CreateIndex(
                name: "IX_CommandAudit_RequestedAtUtc",
                table: "CommandAudit",
                column: "RequestedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_Contacts_Extension",
                table: "Contacts",
                column: "Extension");

            migrationBuilder.CreateIndex(
                name: "IX_Contacts_IsActive",
                table: "Contacts",
                column: "IsActive");

            migrationBuilder.CreateIndex(
                name: "IX_Contacts_Name",
                table: "Contacts",
                column: "Name");

            migrationBuilder.CreateIndex(
                name: "IX_Devices_AllowedSourceIp",
                table: "Devices",
                column: "AllowedSourceIp",
                unique: true,
                filter: "\"IsEnabled\" = 1 AND \"AllowedSourceIp\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Devices_IpAddress",
                table: "Devices",
                column: "IpAddress");

            migrationBuilder.CreateIndex(
                name: "IX_Devices_IsEnabled",
                table: "Devices",
                column: "IsEnabled");

            migrationBuilder.CreateIndex(
                name: "IX_Devices_LocalExtension",
                table: "Devices",
                column: "LocalExtension");

            migrationBuilder.CreateIndex(
                name: "IX_Devices_MacAddress",
                table: "Devices",
                column: "MacAddress",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_HoldIntervals_CallId",
                table: "HoldIntervals",
                column: "CallId");

            migrationBuilder.CreateIndex(
                name: "IX_RawEvents_CallId",
                table: "RawEvents",
                column: "CallId");

            migrationBuilder.CreateIndex(
                name: "IX_RawEvents_DeviceId",
                table: "RawEvents",
                column: "DeviceId");

            migrationBuilder.CreateIndex(
                name: "IX_RawEvents_EventType",
                table: "RawEvents",
                column: "EventType");

            migrationBuilder.CreateIndex(
                name: "IX_RawEvents_ProcessingStatus",
                table: "RawEvents",
                column: "ProcessingStatus");

            migrationBuilder.CreateIndex(
                name: "IX_RawEvents_ReceivedAtUtc",
                table: "RawEvents",
                column: "ReceivedAtUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CommandAudit");

            migrationBuilder.DropTable(
                name: "Contacts");

            migrationBuilder.DropTable(
                name: "HoldIntervals");

            migrationBuilder.DropTable(
                name: "RawEvents");

            migrationBuilder.DropTable(
                name: "Calls");

            migrationBuilder.DropTable(
                name: "Devices");
        }
    }
}
