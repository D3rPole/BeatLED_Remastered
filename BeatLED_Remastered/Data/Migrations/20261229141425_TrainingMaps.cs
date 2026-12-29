using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BeatLED_Remastered.Data.Migrations;

/// <inheritdoc />
public partial class _20261229141425_TrainingMaps : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "TrainingMaps",
            columns: table => new
            {
                Folder = table.Column<string>(type: "TEXT", nullable: false),
                Title = table.Column<string>(type: "TEXT", nullable: false),
                Choice = table.Column<string>(type: "TEXT", nullable: true),
                ChangedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TrainingMaps", x => x.Folder);
            });

        migrationBuilder.CreateTable(
            name: "TrainingMarkers",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Kind = table.Column<string>(type: "TEXT", nullable: false),
                StartMs = table.Column<long>(type: "INTEGER", nullable: false),
                EndMs = table.Column<long>(type: "INTEGER", nullable: true),
                Folder = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TrainingMarkers", x => x.Id);
                table.ForeignKey(
                    name: "FK_TrainingMarkers_TrainingMaps_Folder",
                    column: x => x.Folder,
                    principalTable: "TrainingMaps",
                    principalColumn: "Folder",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_TrainingMarkers_Folder",
            table: "TrainingMarkers",
            column: "Folder");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "TrainingMarkers");

        migrationBuilder.DropTable(
            name: "TrainingMaps");
    }
}
