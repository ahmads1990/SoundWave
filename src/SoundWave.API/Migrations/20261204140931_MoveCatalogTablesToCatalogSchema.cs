using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SoundWave.API.Migrations
{
    /// <inheritdoc />
    public partial class MoveCatalogTablesToCatalogSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "Catalog");

            migrationBuilder.RenameTable(
                name: "Tracks",
                newName: "Tracks",
                newSchema: "Catalog");

            migrationBuilder.RenameTable(
                name: "TrackGenres",
                newName: "TrackGenres",
                newSchema: "Catalog");

            migrationBuilder.RenameTable(
                name: "TrackFiles",
                newName: "TrackFiles",
                newSchema: "Catalog");

            migrationBuilder.RenameTable(
                name: "TrackArtists",
                newName: "TrackArtists",
                newSchema: "Catalog");

            migrationBuilder.RenameTable(
                name: "Genres",
                newName: "Genres",
                newSchema: "Catalog");

            migrationBuilder.RenameTable(
                name: "Artists",
                newName: "Artists",
                newSchema: "Catalog");

            migrationBuilder.RenameTable(
                name: "ArtistAccountApprovals",
                newName: "ArtistAccountApprovals",
                newSchema: "Catalog");

            migrationBuilder.RenameTable(
                name: "Albums",
                newName: "Albums",
                newSchema: "Catalog");

            migrationBuilder.RenameTable(
                name: "AlbumGenres",
                newName: "AlbumGenres",
                newSchema: "Catalog");

            migrationBuilder.RenameTable(
                name: "AlbumArtists",
                newName: "AlbumArtists",
                newSchema: "Catalog");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameTable(
                name: "Tracks",
                schema: "Catalog",
                newName: "Tracks");

            migrationBuilder.RenameTable(
                name: "TrackGenres",
                schema: "Catalog",
                newName: "TrackGenres");

            migrationBuilder.RenameTable(
                name: "TrackFiles",
                schema: "Catalog",
                newName: "TrackFiles");

            migrationBuilder.RenameTable(
                name: "TrackArtists",
                schema: "Catalog",
                newName: "TrackArtists");

            migrationBuilder.RenameTable(
                name: "Genres",
                schema: "Catalog",
                newName: "Genres");

            migrationBuilder.RenameTable(
                name: "Artists",
                schema: "Catalog",
                newName: "Artists");

            migrationBuilder.RenameTable(
                name: "ArtistAccountApprovals",
                schema: "Catalog",
                newName: "ArtistAccountApprovals");

            migrationBuilder.RenameTable(
                name: "Albums",
                schema: "Catalog",
                newName: "Albums");

            migrationBuilder.RenameTable(
                name: "AlbumGenres",
                schema: "Catalog",
                newName: "AlbumGenres");

            migrationBuilder.RenameTable(
                name: "AlbumArtists",
                schema: "Catalog",
                newName: "AlbumArtists");
        }
    }
}
