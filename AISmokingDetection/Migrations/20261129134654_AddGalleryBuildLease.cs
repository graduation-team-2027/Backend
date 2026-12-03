using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AISmokingDetection.Migrations
{
    public partial class AddGalleryBuildLease : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "LastHeartbeatAtUtc",
                table: "GalleryBuilds",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LeaseExpiresAtUtc",
                table: "GalleryBuilds",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LeaseToken",
                table: "GalleryBuilds",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE [GalleryBuilds]
                SET
                    [LastHeartbeatAtUtc] = [StartedAtUtc],
                    [LeaseExpiresAtUtc] =
                        CASE
                            WHEN [Status] = 1 THEN [StartedAtUtc]
                            ELSE COALESCE([CompletedAtUtc], [StartedAtUtc])
                        END,
                    [LeaseToken] = NEWID();
                """);

            migrationBuilder.AlterColumn<DateTime>(
                name: "LastHeartbeatAtUtc",
                table: "GalleryBuilds",
                type: "datetime2",
                nullable: false,
                oldClrType: typeof(DateTime),
                oldType: "datetime2",
                oldNullable: true);

            migrationBuilder.AlterColumn<DateTime>(
                name: "LeaseExpiresAtUtc",
                table: "GalleryBuilds",
                type: "datetime2",
                nullable: false,
                oldClrType: typeof(DateTime),
                oldType: "datetime2",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "LeaseToken",
                table: "GalleryBuilds",
                type: "uniqueidentifier",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LastHeartbeatAtUtc",
                table: "GalleryBuilds");

            migrationBuilder.DropColumn(
                name: "LeaseExpiresAtUtc",
                table: "GalleryBuilds");

            migrationBuilder.DropColumn(
                name: "LeaseToken",
                table: "GalleryBuilds");
        }
    }
}
