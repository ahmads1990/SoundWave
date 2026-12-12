using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SoundWave.API.Migrations
{
    /// <inheritdoc />
    public partial class AddConcurrencyUniqueIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Tracks_AlbumId",
                schema: "Catalog",
                table: "Tracks");

            migrationBuilder.DropIndex(
                name: "IX_PlaylistTracks_PlaylistId_TrackId",
                schema: "Playlist",
                table: "PlaylistTracks");

            migrationBuilder.DropIndex(
                name: "IX_Playlists_OwnerId_IsSystem",
                schema: "Playlist",
                table: "Playlists");

            migrationBuilder.CreateIndex(
                name: "IX_Tracks_AlbumId_TrackNumber",
                schema: "Catalog",
                table: "Tracks",
                columns: new[] { "AlbumId", "TrackNumber" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_PlaylistTracks_PlaylistId_TrackId",
                schema: "Playlist",
                table: "PlaylistTracks",
                columns: new[] { "PlaylistId", "TrackId" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_Playlists_OwnerId_IsSystem",
                schema: "Playlist",
                table: "Playlists",
                column: "OwnerId",
                unique: true,
                filter: "[IsSystem] = 1 AND [IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_ArtistAccountApprovals_UserId_Pending",
                schema: "Catalog",
                table: "ArtistAccountApprovals",
                column: "UserId",
                unique: true,
                filter: "[Status] = 0 AND [IsDeleted] = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Tracks_AlbumId_TrackNumber",
                schema: "Catalog",
                table: "Tracks");

            migrationBuilder.DropIndex(
                name: "IX_PlaylistTracks_PlaylistId_TrackId",
                schema: "Playlist",
                table: "PlaylistTracks");

            migrationBuilder.DropIndex(
                name: "IX_Playlists_OwnerId_IsSystem",
                schema: "Playlist",
                table: "Playlists");

            migrationBuilder.DropIndex(
                name: "IX_ArtistAccountApprovals_UserId_Pending",
                schema: "Catalog",
                table: "ArtistAccountApprovals");

            migrationBuilder.CreateIndex(
                name: "IX_Tracks_AlbumId",
                schema: "Catalog",
                table: "Tracks",
                column: "AlbumId");

            migrationBuilder.CreateIndex(
                name: "IX_PlaylistTracks_PlaylistId_TrackId",
                schema: "Playlist",
                table: "PlaylistTracks",
                columns: new[] { "PlaylistId", "TrackId" });

            migrationBuilder.CreateIndex(
                name: "IX_Playlists_OwnerId_IsSystem",
                schema: "Playlist",
                table: "Playlists",
                columns: new[] { "OwnerId", "IsSystem" });
        }
    }
}
