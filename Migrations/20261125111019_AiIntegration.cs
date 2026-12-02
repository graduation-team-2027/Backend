using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AISmokingDetection.Migrations
{
    /// <inheritdoc />
    public partial class AiIntegration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ProcessingJobs_Incidents_IncidentId",
                table: "ProcessingJobs");

            migrationBuilder.DropIndex(
                name: "IX_ProcessingJobs_IncidentId",
                table: "ProcessingJobs");

            migrationBuilder.RenameColumn(
                name: "IncidentId",
                table: "ProcessingJobs",
                newName: "CameraId");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CapturedAtUtc",
                table: "ProcessingJobs",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ConfigVersion",
                table: "ProcessingJobs",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAtUtc",
                table: "ProcessingJobs",
                type: "datetimeoffset",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<string>(
                name: "ErrorMessage",
                table: "ProcessingJobs",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GalleryVersion",
                table: "ProcessingJobs",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "JobId",
                table: "ProcessingJobs",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LastStatusUpdatedAtUtc",
                table: "ProcessingJobs",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastSubmissionError",
                table: "ProcessingJobs",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SchemaVersion",
                table: "ProcessingJobs",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "StuckFlaggedAtUtc",
                table: "ProcessingJobs",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SubmissionAttempts",
                table: "ProcessingJobs",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SubmittedAtUtc",
                table: "ProcessingJobs",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "UpdatedAtUtc",
                table: "ProcessingJobs",
                type: "datetimeoffset",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<string>(
                name: "VideoId",
                table: "ProcessingJobs",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "VideoReference",
                table: "ProcessingJobs",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "ParticipantId",
                table: "Incidents",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AlterColumn<string>(
                name: "EventType",
                table: "Incidents",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(50)",
                oldMaxLength: 50);

            migrationBuilder.AlterColumn<int>(
                name: "CameraId",
                table: "Incidents",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<double>(
                name: "EndTimeSeconds",
                table: "Incidents",
                type: "float",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<int>(
                name: "ProcessingJobId",
                table: "Incidents",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<double>(
                name: "StartTimeSeconds",
                table: "Incidents",
                type: "float",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<string>(
                name: "TrackId",
                table: "Incidents",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_ProcessingJobs_JobId",
                table: "ProcessingJobs",
                column: "JobId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProcessingJobs_Status_UpdatedAtUtc",
                table: "ProcessingJobs",
                columns: new[] { "Status", "UpdatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ProcessingJobs_VideoId",
                table: "ProcessingJobs",
                column: "VideoId");

            migrationBuilder.CreateIndex(
                name: "IX_Incidents_ProcessingJobId",
                table: "Incidents",
                column: "ProcessingJobId");

            migrationBuilder.AddForeignKey(
                name: "FK_Incidents_ProcessingJobs_ProcessingJobId",
                table: "Incidents",
                column: "ProcessingJobId",
                principalTable: "ProcessingJobs",
                principalColumn: "ProcessingJobId",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Incidents_ProcessingJobs_ProcessingJobId",
                table: "Incidents");

            migrationBuilder.DropIndex(
                name: "IX_ProcessingJobs_JobId",
                table: "ProcessingJobs");

            migrationBuilder.DropIndex(
                name: "IX_ProcessingJobs_Status_UpdatedAtUtc",
                table: "ProcessingJobs");

            migrationBuilder.DropIndex(
                name: "IX_ProcessingJobs_VideoId",
                table: "ProcessingJobs");

            migrationBuilder.DropIndex(
                name: "IX_Incidents_ProcessingJobId",
                table: "Incidents");

            migrationBuilder.DropColumn(
                name: "CapturedAtUtc",
                table: "ProcessingJobs");

            migrationBuilder.DropColumn(
                name: "ConfigVersion",
                table: "ProcessingJobs");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                table: "ProcessingJobs");

            migrationBuilder.DropColumn(
                name: "ErrorMessage",
                table: "ProcessingJobs");

            migrationBuilder.DropColumn(
                name: "GalleryVersion",
                table: "ProcessingJobs");

            migrationBuilder.DropColumn(
                name: "JobId",
                table: "ProcessingJobs");

            migrationBuilder.DropColumn(
                name: "LastStatusUpdatedAtUtc",
                table: "ProcessingJobs");

            migrationBuilder.DropColumn(
                name: "LastSubmissionError",
                table: "ProcessingJobs");

            migrationBuilder.DropColumn(
                name: "SchemaVersion",
                table: "ProcessingJobs");

            migrationBuilder.DropColumn(
                name: "StuckFlaggedAtUtc",
                table: "ProcessingJobs");

            migrationBuilder.DropColumn(
                name: "SubmissionAttempts",
                table: "ProcessingJobs");

            migrationBuilder.DropColumn(
                name: "SubmittedAtUtc",
                table: "ProcessingJobs");

            migrationBuilder.DropColumn(
                name: "UpdatedAtUtc",
                table: "ProcessingJobs");

            migrationBuilder.DropColumn(
                name: "VideoId",
                table: "ProcessingJobs");

            migrationBuilder.DropColumn(
                name: "VideoReference",
                table: "ProcessingJobs");

            migrationBuilder.DropColumn(
                name: "EndTimeSeconds",
                table: "Incidents");

            migrationBuilder.DropColumn(
                name: "ProcessingJobId",
                table: "Incidents");

            migrationBuilder.DropColumn(
                name: "StartTimeSeconds",
                table: "Incidents");

            migrationBuilder.DropColumn(
                name: "TrackId",
                table: "Incidents");

            migrationBuilder.RenameColumn(
                name: "CameraId",
                table: "ProcessingJobs",
                newName: "IncidentId");

            migrationBuilder.AlterColumn<int>(
                name: "ParticipantId",
                table: "Incidents",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "EventType",
                table: "Incidents",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(30)",
                oldMaxLength: 30);

            migrationBuilder.AlterColumn<int>(
                name: "CameraId",
                table: "Incidents",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProcessingJobs_IncidentId",
                table: "ProcessingJobs",
                column: "IncidentId");

            migrationBuilder.AddForeignKey(
                name: "FK_ProcessingJobs_Incidents_IncidentId",
                table: "ProcessingJobs",
                column: "IncidentId",
                principalTable: "Incidents",
                principalColumn: "IncidentId",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
