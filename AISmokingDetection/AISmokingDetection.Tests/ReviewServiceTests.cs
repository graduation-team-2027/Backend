using AISmokingDetection.Business.Services;
using AISmokingDetection.Data;
using AISmokingDetection.DTOs.ReviewHistory;
using AISmokingDetection.Entities;
using AISmokingDetection.Model;
using Microsoft.EntityFrameworkCore;

namespace AISmokingDetection.Tests;

public class ReviewServiceTests
{
    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"ReviewTests_{Guid.NewGuid()}")
            .Options;

        return new AppDbContext(options);
    }

    private static async Task<Incident> SeedIncidentAsync(
        AppDbContext context,
        IncidentStatus status = IncidentStatus.Suspected)
    {
        context.Cameras.Add(new Camera
        {
            CameraId = 1,
            Name = "Test Camera",
            CameraCode = "TEST-C001",
            LocationId = 1,
            IsActive = true
        });

        var incident = new Incident
        {
            EventId = Guid.NewGuid(),
            CameraId = 1,
            EventType = "Smoking",
            Status = status
        };

        context.Incidents.Add(incident);
        await context.SaveChangesAsync();

        return incident;
    }

    private static async Task<Staff> SeedStaffAsync(
        AppDbContext context,
        bool isActive = true)
    {
        var staff = new Staff
        {
            FullName = "Test Reviewer",
            Email = $"reviewer-{Guid.NewGuid()}@test.local",
            PasswordHash = "test-hash",
            Role = "Reviewer",
            IsActive = isActive
        };

        context.Staff.Add(staff);
        await context.SaveChangesAsync();

        return staff;
    }

    private static CreateReviewDto ValidDto(string decision = "Confirmed")
    {
        return new CreateReviewDto
        {
            Decision = decision,
            ReviewReason = "Verified during testing"
        };
    }

    [Fact]
    public async Task CreateReviewAsync_MissingReviewer_ThrowsUnauthorizedAccessException()
    {
        await using var context = CreateContext();
        var incident = await SeedIncidentAsync(context);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => new ReviewService(context).CreateReviewAsync(
                incident.IncidentId, 999, ValidDto()));

        Assert.Empty(context.ReviewHistories);
    }

    [Fact]
    public async Task CreateReviewAsync_InactiveReviewer_ThrowsUnauthorizedAccessException()
    {
        await using var context = CreateContext();
        var incident = await SeedIncidentAsync(context);
        var staff = await SeedStaffAsync(context, false);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => new ReviewService(context).CreateReviewAsync(
                incident.IncidentId, staff.StaffId, ValidDto()));

        Assert.Empty(context.ReviewHistories);
    }

    [Fact]
    public async Task CreateReviewAsync_MissingIncident_ThrowsKeyNotFoundException()
    {
        await using var context = CreateContext();
        var staff = await SeedStaffAsync(context);

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => new ReviewService(context).CreateReviewAsync(
                999, staff.StaffId, ValidDto()));

        Assert.Empty(context.ReviewHistories);
    }

    [Fact]
    public async Task CreateReviewAsync_InvalidDecision_ThrowsArgumentException()
    {
        await using var context = CreateContext();
        var incident = await SeedIncidentAsync(context);
        var staff = await SeedStaffAsync(context);

        await Assert.ThrowsAsync<ArgumentException>(
            () => new ReviewService(context).CreateReviewAsync(
                incident.IncidentId, staff.StaffId, ValidDto("Invalid")));

        Assert.Equal(IncidentStatus.Suspected, incident.Status);
        Assert.Empty(context.ReviewHistories);
    }

    [Theory]
    [InlineData("Suspected")]
    [InlineData("Resolved")]
    public async Task CreateReviewAsync_DisallowedDecision_ThrowsArgumentException(
        string decision)
    {
        await using var context = CreateContext();
        var incident = await SeedIncidentAsync(context);
        var staff = await SeedStaffAsync(context);

        await Assert.ThrowsAsync<ArgumentException>(
            () => new ReviewService(context).CreateReviewAsync(
                incident.IncidentId, staff.StaffId, ValidDto(decision)));

        Assert.Empty(context.ReviewHistories);
    }

    [Theory]
    [InlineData(IncidentStatus.Resolved)]
    [InlineData(IncidentStatus.Rejected)]
    public async Task CreateReviewAsync_ClosedIncident_ThrowsInvalidOperationException(
        IncidentStatus status)
    {
        await using var context = CreateContext();
        var incident = await SeedIncidentAsync(context, status);
        var staff = await SeedStaffAsync(context);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => new ReviewService(context).CreateReviewAsync(
                incident.IncidentId, staff.StaffId, ValidDto("Confirmed")));

        Assert.Empty(context.ReviewHistories);
    }

    [Fact]
    public async Task CreateReviewAsync_ConfirmedIncident_CannotBeConfirmedAgain()
    {
        await using var context = CreateContext();
        var incident = await SeedIncidentAsync(
            context, IncidentStatus.Confirmed);
        var staff = await SeedStaffAsync(context);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => new ReviewService(context).CreateReviewAsync(
                incident.IncidentId, staff.StaffId, ValidDto("Confirmed")));

        Assert.Empty(context.ReviewHistories);
    }

    [Theory]
    [InlineData("Confirmed", IncidentStatus.Confirmed)]
    [InlineData("Rejected", IncidentStatus.Rejected)]
    [InlineData("Unresolved", IncidentStatus.Unresolved)]
    public async Task CreateReviewAsync_ValidDecision_CreatesReviewAndUpdatesIncident(
        string decision,
        IncidentStatus expectedStatus)
    {
        await using var context = CreateContext();
        var incident = await SeedIncidentAsync(context);
        var staff = await SeedStaffAsync(context);
        var before = DateTime.UtcNow;

        var result = await new ReviewService(context).CreateReviewAsync(
            incident.IncidentId, staff.StaffId, ValidDto(decision));

        var after = DateTime.UtcNow;

        Assert.True(result.ReviewHistoryId > 0);
        Assert.Equal(incident.IncidentId, result.IncidentId);
        Assert.Equal(staff.StaffId, result.ReviewerId);
        Assert.Equal(decision, result.Decision);
        Assert.Equal("Verified during testing", result.ReviewReason);
        Assert.InRange(result.ReviewedAt, before, after);

        Assert.Equal(expectedStatus, incident.Status);
        Assert.Equal(ReviewStatus.Reviewed, incident.ReviewStatus);
        Assert.InRange(incident.UpdatedAt, before, after);
        Assert.Single(context.ReviewHistories);
    }

    [Fact]
    public async Task CreateReviewAsync_ConfirmedIncident_CanBeRejected()
    {
        await using var context = CreateContext();
        var incident = await SeedIncidentAsync(
            context, IncidentStatus.Confirmed);
        var staff = await SeedStaffAsync(context);

        var result = await new ReviewService(context).CreateReviewAsync(
            incident.IncidentId, staff.StaffId, ValidDto("Rejected"));

        Assert.Equal("Rejected", result.Decision);
        Assert.Equal(IncidentStatus.Rejected, incident.Status);
    }

    [Fact]
    public async Task GetReviewsByIncidentIdAsync_MissingIncident_ThrowsKeyNotFoundException()
    {
        await using var context = CreateContext();

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => new ReviewService(context).GetReviewsByIncidentIdAsync(999));
    }

    [Fact]
    public async Task GetReviewsByIncidentIdAsync_ReturnsEmptyList_WhenNoReviewsExist()
    {
        await using var context = CreateContext();
        var incident = await SeedIncidentAsync(context);

        var result = await new ReviewService(context)
            .GetReviewsByIncidentIdAsync(incident.IncidentId);

        Assert.Empty(result);
    }

    [Fact]
    public async Task GetReviewsByIncidentIdAsync_ReturnsReviewsNewestFirst()
    {
        await using var context = CreateContext();
        var incident = await SeedIncidentAsync(context);
        var staff = await SeedStaffAsync(context);

        var older = new ReviewHistory
        {
            IncidentId = incident.IncidentId,
            ReviewerId = staff.StaffId,
            Decision = "Unresolved",
            ReviewedAt = DateTime.UtcNow.AddMinutes(-10)
        };

        var newer = new ReviewHistory
        {
            IncidentId = incident.IncidentId,
            ReviewerId = staff.StaffId,
            Decision = "Confirmed",
            ReviewedAt = DateTime.UtcNow
        };

        context.ReviewHistories.AddRange(older, newer);
        await context.SaveChangesAsync();

        var result = await new ReviewService(context)
            .GetReviewsByIncidentIdAsync(incident.IncidentId);

        Assert.Equal(2, result.Count);
        Assert.Equal("Confirmed", result[0].Decision);
        Assert.Equal("Unresolved", result[1].Decision);
    }

    [Fact]
    public async Task GetReviewsByIncidentIdAsync_ReturnsOnlyRequestedIncidentReviews()
    {
        await using var context = CreateContext();
        var first = await SeedIncidentAsync(context);
        var second = new Incident
        {
            EventId = Guid.NewGuid(),
            CameraId = 1,
            EventType = "Vaping"
        };
        context.Incidents.Add(second);

        var staff = await SeedStaffAsync(context);
        context.ReviewHistories.AddRange(
            new ReviewHistory
            {
                IncidentId = first.IncidentId,
                ReviewerId = staff.StaffId,
                Decision = "Confirmed"
            },
            new ReviewHistory
            {
                IncidentId = second.IncidentId,
                ReviewerId = staff.StaffId,
                Decision = "Rejected"
            });

        await context.SaveChangesAsync();

        var result = await new ReviewService(context)
            .GetReviewsByIncidentIdAsync(first.IncidentId);

        var review = Assert.Single(result);
        Assert.Equal(first.IncidentId, review.IncidentId);
        Assert.Equal("Confirmed", review.Decision);
    }
}
