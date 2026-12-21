using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BeatLED_Remastered.Data.Migrations;

/// <inheritdoc />
public partial class _20261221132143_InitialConfiguration : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Devices",
            columns: table => new
            {
                ID = table.Column<string>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", nullable: true),
                CreationDate = table.Column<DateTime>(type: "TEXT", nullable: false),
                DeviceEffect = table.Column<string>(type: "TEXT", nullable: true),
                RefreshRate = table.Column<int>(type: "INTEGER", nullable: false),
                LEDCount = table.Column<int>(type: "INTEGER", nullable: false),
                DeviceType = table.Column<string>(type: "TEXT", maxLength: 13, nullable: false),
                IPAddress = table.Column<string>(type: "TEXT", nullable: true),
                Port = table.Column<ushort>(type: "INTEGER", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Devices", x => x.ID);
            });

        migrationBuilder.CreateTable(
            name: "EffectPresets",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                EffectType = table.Column<string>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", nullable: true),
                JsonData = table.Column<string>(type: "TEXT", nullable: true),
                CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_EffectPresets", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Settings",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false),
                General_BeatmapDirectory = table.Column<string>(type: "TEXT", nullable: true),
                Audio_BufferSize = table.Column<int>(type: "INTEGER", nullable: false),
                Audio_CaptureDeviceId = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Settings", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "FixtureMappings",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                BeatmapEventType = table.Column<int>(type: "INTEGER", nullable: false),
                StartIndex = table.Column<int>(type: "INTEGER", nullable: false),
                EndIndex = table.Column<int>(type: "INTEGER", nullable: false),
                Reverse = table.Column<bool>(type: "INTEGER", nullable: false),
                Mirror = table.Column<bool>(type: "INTEGER", nullable: false),
                SegmentId = table.Column<Guid>(type: "TEXT", nullable: true),
                DeviceId = table.Column<string>(type: "TEXT", nullable: false),
                Environment = table.Column<string>(type: "TEXT", nullable: false),
                MappingType = table.Column<string>(type: "TEXT", maxLength: 21, nullable: false),
                Position = table.Column<int>(type: "INTEGER", nullable: false),
                ClipEdges = table.Column<bool>(type: "INTEGER", nullable: true),
                Blur = table.Column<float>(type: "REAL", nullable: true),
                KickSpeed = table.Column<float>(type: "REAL", nullable: true),
                SlowdownHalfLife = table.Column<float>(type: "REAL", nullable: true),
                KickDirection = table.Column<string>(type: "TEXT", nullable: true),
                LaserSpeedFactor = table.Column<float>(type: "REAL", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FixtureMappings", x => x.Id);
                table.ForeignKey(
                    name: "FK_FixtureMappings_Devices_DeviceId",
                    column: x => x.DeviceId,
                    principalTable: "Devices",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Segments",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Start = table.Column<int>(type: "INTEGER", nullable: false),
                Stop = table.Column<int>(type: "INTEGER", nullable: false),
                Reverse = table.Column<bool>(type: "INTEGER", nullable: false),
                Mirror = table.Column<bool>(type: "INTEGER", nullable: false),
                Effect = table.Column<string>(type: "TEXT", nullable: true),
                DeviceId = table.Column<string>(type: "TEXT", nullable: false),
                Position = table.Column<int>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Segments", x => x.Id);
                table.ForeignKey(
                    name: "FK_Segments_Devices_DeviceId",
                    column: x => x.DeviceId,
                    principalTable: "Devices",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_EffectPresets_EffectType",
            table: "EffectPresets",
            column: "EffectType");

        migrationBuilder.CreateIndex(
            name: "IX_FixtureMappings_DeviceId_Environment",
            table: "FixtureMappings",
            columns: new[] { "DeviceId", "Environment" });

        migrationBuilder.CreateIndex(
            name: "IX_Segments_DeviceId",
            table: "Segments",
            column: "DeviceId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "EffectPresets");

        migrationBuilder.DropTable(
            name: "FixtureMappings");

        migrationBuilder.DropTable(
            name: "Segments");

        migrationBuilder.DropTable(
            name: "Settings");

        migrationBuilder.DropTable(
            name: "Devices");
    }
}
