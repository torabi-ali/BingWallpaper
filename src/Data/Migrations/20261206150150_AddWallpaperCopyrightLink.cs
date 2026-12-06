using Microsoft.EntityFrameworkCore.Migrations;

namespace BingWallpaper.Data.Migrations;

/// <inheritdoc />
public partial class AddWallpaperCopyrightLink : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "CopyrightLink",
            table: "Images",
            type: "TEXT",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "CopyrightLink",
            table: "Images");
    }
}
