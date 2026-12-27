using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BeatLED_Remastered.Data.Migrations;

/// <inheritdoc />
public partial class _20261227202217_LookAhead : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Audio_CableDeviceId",
            table: "Settings",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "Audio_LookAhead",
            table: "Settings",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<double>(
            name: "Audio_LookAheadSeconds",
            table: "Settings",
            type: "REAL",
            nullable: false,
            defaultValue: 1.5);

        migrationBuilder.AddColumn<string>(
            name: "Audio_PlaybackDeviceId",
            table: "Settings",
            type: "TEXT",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Audio_CableDeviceId",
            table: "Settings");

        migrationBuilder.DropColumn(
            name: "Audio_LookAhead",
            table: "Settings");

        migrationBuilder.DropColumn(
            name: "Audio_LookAheadSeconds",
            table: "Settings");

        migrationBuilder.DropColumn(
            name: "Audio_PlaybackDeviceId",
            table: "Settings");
    }
}
