using AISmokingDetection.Business.Services;
using AISmokingDetection.Data;
using AISmokingDetection.DTOs.Evidence;
using AISmokingDetection.Model;
using Microsoft.EntityFrameworkCore;

namespace AISmokingDetection.Tests;

public class EvidenceServiceTests
{
    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"EvidenceTests_{Guid.NewGuid()}")
            .Options;

        return new AppDbContext(options);
    }

    private static async Task<Incident> SeedIncidentAsync(AppDbContext context)
    {
        context.Cameras.Add(new AISmokingDetection.Entities.Camera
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
            EventType = "Smoking"
        };

        context.Incidents.Add(incident);
        await context.SaveChangesAsync();

        return incident;
    }

    private static CreateEvidenceDto ValidDto(int incidentId)
    {
        return new CreateEvidenceDto
        {
            IncidentId = incidentId,
            EvidenceType = "Image",
            StorageReference = "test/evidence/image.jpg",
            AvailabilityStatus = "available"
        };
    }

    [Fact]
    public async Task CreateEvidenceAsync_InvalidIncidentId_ThrowsArgumentException()
    {
        await using var context = CreateContext();
        var dto = ValidDto(0);

        var service = new EvidenceService(context);

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.CreateEvidenceAsync(dto));

        Assert.Empty(context.Evidences);
    }

    [Fact]
    public async Task CreateEvidenceAsync_MissingIncident_ThrowsKeyNotFoundException()
    {
        await using var context = CreateContext();
        var dto = ValidDto(999);

        var service = new EvidenceService(context);

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.CreateEvidenceAsync(dto));

        Assert.Empty(context.Evidences);
    }

    [Fact]
    public async Task CreateEvidenceAsync_ValidDto_CreatesEvidence()
    {
        await using var context = CreateContext();
        var incident = await SeedIncidentAsync(context);
        var dto = ValidDto(incident.IncidentId);

        var beforeCreation = DateTime.UtcNow;

        var result = await new EvidenceService(context).CreateEvidenceAsync(dto);

        var afterCreation = DateTime.UtcNow;

        Assert.NotEqual(Guid.Empty, result.EvidenceId);
        Assert.Equal(incident.IncidentId, result.IncidentId);
        Assert.Equal("Image", result.EvidenceType);
        Assert.Equal("test/evidence/image.jpg", result.StorageReference);
        Assert.Equal("available", result.AvailabilityStatus);
        Assert.Equal(DateTimeKind.Utc, result.CreatedAt.Kind);
        Assert.InRange(result.CreatedAt, beforeCreation, afterCreation);
        Assert.Single(context.Evidences);
    }

    [Fact]
    public async Task CreateEvidenceAsync_PreservesCustomAvailabilityStatus()
    {
        await using var context = CreateContext();
        var incident = await SeedIncidentAsync(context);
        var dto = ValidDto(incident.IncidentId);
        dto.AvailabilityStatus = "archived";

        var result = await new EvidenceService(context).CreateEvidenceAsync(dto);

        Assert.Equal("archived", result.AvailabilityStatus);

        var saved = await context.Evidences.SingleAsync();
        Assert.Equal("archived", saved.AvailabilityStatus);
    }

    [Fact]
    public async Task GetEvidenceByIncidentIdAsync_ReturnsRelatedEvidenceOnly()
    {
        await using var context = CreateContext();
        var firstIncident = await SeedIncidentAsync(context);

        var secondIncident = new Incident
        {
            EventId = Guid.NewGuid(),
            CameraId = 1,
            EventType = "Vaping"
        };

        context.Incidents.Add(secondIncident);
        await context.SaveChangesAsync();

        context.Evidences.AddRange(
            new Evidence
            {
                EvidenceId = Guid.NewGuid(),
                IncidentId = firstIncident.IncidentId,
                EvidenceType = "Image",
                StorageReference = "first/image.jpg"
            },
            new Evidence
            {
                EvidenceId = Guid.NewGuid(),
                IncidentId = secondIncident.IncidentId,
                EvidenceType = "Video",
                StorageReference = "second/video.mp4"
            });

        await context.SaveChangesAsync();

        var result = await new EvidenceService(context)
            .GetEvidenceByIncidentIdAsync(firstIncident.IncidentId);

        var evidence = Assert.Single(result);
        Assert.Equal("Image", evidence.EvidenceType);
        Assert.Equal(firstIncident.IncidentId, evidence.IncidentId);
    }

    [Fact]
    public async Task GetEvidenceByIncidentIdAsync_ReturnsEmptyList_WhenNoEvidenceExists()
    {
        await using var context = CreateContext();
        var incident = await SeedIncidentAsync(context);

        var result = await new EvidenceService(context)
            .GetEvidenceByIncidentIdAsync(incident.IncidentId);

        Assert.Empty(result);
    }

    [Fact]
    public async Task GetEvidenceByIncidentIdAsync_MissingIncident_ThrowsKeyNotFoundException()
    {
        await using var context = CreateContext();

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => new EvidenceService(context).GetEvidenceByIncidentIdAsync(999));
    }

    [Fact]
    public async Task GetEvidenceByIdAsync_ReturnsEvidence_WhenItExists()
    {
        await using var context = CreateContext();
        var incident = await SeedIncidentAsync(context);

        var evidence = new Evidence
        {
            EvidenceId = Guid.NewGuid(),
            IncidentId = incident.IncidentId,
            EvidenceType = "Video",
            StorageReference = "test/evidence/video.mp4",
            AvailabilityStatus = "available"
        };

        context.Evidences.Add(evidence);
        await context.SaveChangesAsync();

        var result = await new EvidenceService(context)
            .GetEvidenceByIdAsync(evidence.EvidenceId);

        Assert.NotNull(result);
        Assert.Equal(evidence.EvidenceId, result.EvidenceId);
        Assert.Equal(evidence.IncidentId, result.IncidentId);
        Assert.Equal("Video", result.EvidenceType);
        Assert.Equal("test/evidence/video.mp4", result.StorageReference);
        Assert.Equal("available", result.AvailabilityStatus);
    }

    [Fact]
    public async Task GetEvidenceByIdAsync_ReturnsNull_WhenEvidenceDoesNotExist()
    {
        await using var context = CreateContext();

        var result = await new EvidenceService(context)
            .GetEvidenceByIdAsync(Guid.NewGuid());

        Assert.Null(result);
    }
}
