using AISmokingDetection.Business.Services;
using AISmokingDetection.Data;
using AISmokingDetection.DTOs.Incident;
using AISmokingDetection.Entities;
using AISmokingDetection.Model;
using Microsoft.EntityFrameworkCore;

namespace AISmokingDetection.Tests;

public class IncidentServiceTests
{
    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"IncidentTests_{Guid.NewGuid()}")
            .Options;

        return new AppDbContext(options);
    }

    private static async Task SeedCameraAsync(AppDbContext context, bool isActive = true)
    {
        context.Cameras.Add(new Camera
        {
            CameraId = 1,
            Name = "Test Camera",
            CameraCode = "TEST-C001",
            LocationId = 1,
            IsActive = isActive
        });

        await context.SaveChangesAsync();
    }

    private static async Task SeedParticipantAsync(AppDbContext context, bool isActive = true)
    {
        context.Participants.Add(new Participant
        {
            ParticipantId = 1,
            FullName = "Test Participant",
            ParticipantCode = "TEST-P001",
            IsActive = isActive
        });

        await context.SaveChangesAsync();
    }

    private static CreateIncidentDto ValidDto()
    {
        return new CreateIncidentDto
        {
            EventId = Guid.NewGuid(),
            CameraId = 1,
            EventType = "Smoking",
            IdentityStatus = IdentityStatus.Unknown
        };
    }

    [Fact]
    public async Task CreateIncidentAsync_EmptyEventId_ThrowsArgumentException()
    {
        await using var context = CreateContext();
        var dto = ValidDto();
        dto.EventId = Guid.Empty;

        var service = new IncidentService(context);

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.CreateIncidentAsync(dto));
    }

    [Fact]
    public async Task CreateIncidentAsync_InvalidCameraId_ThrowsArgumentException()
    {
        await using var context = CreateContext();
        var dto = ValidDto();
        dto.CameraId = 0;

        var service = new IncidentService(context);

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.CreateIncidentAsync(dto));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t")]
    public async Task CreateIncidentAsync_BlankEventType_ThrowsArgumentException(string eventType)
    {
        await using var context = CreateContext();
        var dto = ValidDto();
        dto.EventType = eventType;

        var service = new IncidentService(context);

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.CreateIncidentAsync(dto));
    }

    [Fact]
    public async Task CreateIncidentAsync_CameraDoesNotExist_ThrowsArgumentException()
    {
        await using var context = CreateContext();
        var service = new IncidentService(context);

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.CreateIncidentAsync(ValidDto()));
    }

    [Fact]
    public async Task CreateIncidentAsync_InactiveCamera_ThrowsArgumentException()
    {
        await using var context = CreateContext();
        await SeedCameraAsync(context, false);

        var service = new IncidentService(context);

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.CreateIncidentAsync(ValidDto()));
    }

    [Fact]
    public async Task CreateIncidentAsync_InvalidIdentityStatus_ThrowsArgumentException()
    {
        await using var context = CreateContext();
        await SeedCameraAsync(context);

        var dto = ValidDto();
        dto.IdentityStatus = (IdentityStatus)999;

        var service = new IncidentService(context);

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.CreateIncidentAsync(dto));
    }

    [Fact]
    public async Task CreateIncidentAsync_MatchedCandidateWithoutParticipant_ThrowsArgumentException()
    {
        await using var context = CreateContext();
        await SeedCameraAsync(context);

        var dto = ValidDto();
        dto.IdentityStatus = IdentityStatus.MatchedCandidate;

        var service = new IncidentService(context);

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.CreateIncidentAsync(dto));
    }

    [Fact]
    public async Task CreateIncidentAsync_MatchedCandidateWithInactiveParticipant_ThrowsArgumentException()
    {
        await using var context = CreateContext();
        await SeedCameraAsync(context);
        await SeedParticipantAsync(context, false);

        var dto = ValidDto();
        dto.IdentityStatus = IdentityStatus.MatchedCandidate;
        dto.ParticipantId = 1;

        var service = new IncidentService(context);

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.CreateIncidentAsync(dto));
    }

    [Fact]
    public async Task CreateIncidentAsync_MatchedCandidateWithMissingParticipant_ThrowsArgumentException()
    {
        await using var context = CreateContext();
        await SeedCameraAsync(context);

        var dto = ValidDto();
        dto.IdentityStatus = IdentityStatus.MatchedCandidate;
        dto.ParticipantId = 999;

        var service = new IncidentService(context);

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.CreateIncidentAsync(dto));
    }

    [Theory]
    [InlineData(IdentityStatus.Unknown)]
    [InlineData(IdentityStatus.InsufficientQuality)]
    public async Task CreateIncidentAsync_NonMatchedIdentityWithParticipant_ThrowsArgumentException(
        IdentityStatus identityStatus)
    {
        await using var context = CreateContext();
        await SeedCameraAsync(context);

        var dto = ValidDto();
        dto.IdentityStatus = identityStatus;
        dto.ParticipantId = 1;

        var service = new IncidentService(context);

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.CreateIncidentAsync(dto));
    }

    [Fact]
    public async Task CreateIncidentAsync_ValidUnknownIdentity_CreatesPendingIncident()
    {
        await using var context = CreateContext();
        await SeedCameraAsync(context);

        var dto = ValidDto();
        var service = new IncidentService(context);

        var result = await service.CreateIncidentAsync(dto);

        Assert.Equal(dto.EventId, result.EventId);
        Assert.Equal(dto.CameraId, result.CameraId);
        Assert.Equal(IncidentStatus.Suspected, result.Status);
        Assert.Equal(IdentityStatus.Unknown, result.IdentityStatus);
        Assert.Equal(ReviewStatus.Pending, result.ReviewStatus);
        Assert.Null(result.ParticipantId);
        Assert.Empty(result.Evidences);
        Assert.Empty(result.ProcessingJobs);
        Assert.Single(context.Incidents);
    }

    [Fact]
    public async Task CreateIncidentAsync_ExistingEventId_ThrowsInvalidOperationException()
    {
        await using var context = CreateContext();
        await SeedCameraAsync(context);

        var dto = ValidDto();

        context.Incidents.Add(new Incident
        {
            EventId = dto.EventId,
            CameraId = dto.CameraId,
            EventType = "Smoking"
        });

        await context.SaveChangesAsync();

        var service = new IncidentService(context);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CreateIncidentAsync(dto));
    }

    [Fact]
    public async Task CreateIncidentAsync_ValidMatchedCandidate_CreatesIncident()
    {
        await using var context = CreateContext();
        await SeedCameraAsync(context);
        await SeedParticipantAsync(context);

        var dto = ValidDto();
        dto.IdentityStatus = IdentityStatus.MatchedCandidate;
        dto.ParticipantId = 1;

        var service = new IncidentService(context);

        var result = await service.CreateIncidentAsync(dto);

        Assert.Equal(1, result.ParticipantId);
        Assert.Equal(IdentityStatus.MatchedCandidate, result.IdentityStatus);
        Assert.Single(context.Incidents);
    }

    [Fact]
    public async Task GetAllIncidentsAsync_ReturnsAllIncidents()
    {
        await using var context = CreateContext();
        await SeedCameraAsync(context);

        context.Incidents.AddRange(
            new Incident { EventId = Guid.NewGuid(), CameraId = 1, EventType = "Smoking" },
            new Incident { EventId = Guid.NewGuid(), CameraId = 1, EventType = "Vaping" });

        await context.SaveChangesAsync();

        var result = await new IncidentService(context).GetAllIncidentsAsync();

        Assert.Equal(2, result.Count);
        Assert.Contains(result, x => x.EventType == "Smoking");
        Assert.Contains(result, x => x.EventType == "Vaping");
    }

    [Fact]
    public async Task GetAllIncidentsAsync_ReturnsEmptyList_WhenNoIncidentsExist()
    {
        await using var context = CreateContext();

        var result = await new IncidentService(context).GetAllIncidentsAsync();

        Assert.Empty(result);
    }

    [Fact]
    public async Task GetIncidentByIdAsync_ReturnsIncident_WhenItExists()
    {
        await using var context = CreateContext();
        await SeedCameraAsync(context);

        var incident = new Incident
        {
            EventId = Guid.NewGuid(),
            CameraId = 1,
            EventType = "Smoking"
        };

        context.Incidents.Add(incident);
        await context.SaveChangesAsync();

        var result = await new IncidentService(context).GetIncidentByIdAsync(incident.IncidentId);

        Assert.NotNull(result);
        Assert.Equal(incident.IncidentId, result.IncidentId);
        Assert.Equal(incident.EventId, result.EventId);
    }

    [Fact]
    public async Task GetIncidentByIdAsync_ReturnsNull_WhenIncidentDoesNotExist()
    {
        await using var context = CreateContext();

        var result = await new IncidentService(context).GetIncidentByIdAsync(999);

        Assert.Null(result);
    }

    [Fact]
    public async Task GetIncidentByIdAsync_MapsRelatedEvidenceAndProcessingJobs()
    {
        await using var context = CreateContext();
        await SeedCameraAsync(context);

        var incident = new Incident
        {
            EventId = Guid.NewGuid(),
            CameraId = 1,
            EventType = "Smoking"
        };

        incident.Evidences.Add(new Evidence
        {
            EvidenceId = Guid.NewGuid(),
            EvidenceType = "Image",
            StorageReference = "test/evidence/image.jpg",
            AvailabilityStatus = "available"
        });

        incident.ProcessingJobs.Add(new ProcessingJob
        {
            Status = ProcessingJobStatus.Completed,
            ModelVersion = "test-model",
            DataOrigin = "test"
        });

        context.Incidents.Add(incident);
        await context.SaveChangesAsync();

        var result = await new IncidentService(context).GetIncidentByIdAsync(incident.IncidentId);

        Assert.NotNull(result);

        var evidence = Assert.Single(result.Evidences);
        Assert.Equal("Image", evidence.EvidenceType);
        Assert.Equal(incident.IncidentId, evidence.IncidentId);

        var job = Assert.Single(result.ProcessingJobs);
        Assert.Equal(ProcessingJobStatus.Completed, job.Status);
        Assert.Equal("test-model", job.ModelVersion);
        Assert.Equal(incident.IncidentId, job.IncidentId);
    }

    [Fact]
    public async Task CreateIncidentAsync_PreservesConfidenceScore()
    {
        await using var context = CreateContext();
        await SeedCameraAsync(context);

        var dto = ValidDto();
        dto.ConfidenceScore = 0.8732m;

        var result = await new IncidentService(context).CreateIncidentAsync(dto);

        Assert.Equal(0.8732m, result.ConfidenceScore);

        var savedIncident = await context.Incidents.SingleAsync();
        Assert.Equal(0.8732m, savedIncident.ConfidenceScore);
    }

    [Fact]
    public async Task CreateIncidentAsync_SetsUtcTimestampsWithinExecutionWindow()
    {
        await using var context = CreateContext();
        await SeedCameraAsync(context);

        var dto = ValidDto();
        var beforeCreation = DateTime.UtcNow;

        var result = await new IncidentService(context).CreateIncidentAsync(dto);

        var afterCreation = DateTime.UtcNow;

        Assert.Equal(DateTimeKind.Utc, result.CreatedAt.Kind);
        Assert.Equal(DateTimeKind.Utc, result.UpdatedAt.Kind);

        Assert.InRange(result.CreatedAt, beforeCreation, afterCreation);
        Assert.InRange(result.UpdatedAt, beforeCreation, afterCreation);
    }

    [Fact]
    public async Task CreateIncidentAsync_DuplicateEventId_DoesNotAddAnotherIncident()
    {
        await using var context = CreateContext();
        await SeedCameraAsync(context);

        var dto = ValidDto();

        context.Incidents.Add(new Incident
        {
            EventId = dto.EventId,
            CameraId = dto.CameraId,
            EventType = "Smoking"
        });

        await context.SaveChangesAsync();

        var service = new IncidentService(context);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CreateIncidentAsync(dto));

        Assert.Equal(1, await context.Incidents.CountAsync());
    }

    [Fact]
    public async Task GetIncidentByIdAsync_MapsAllScalarProperties()
    {
        await using var context = CreateContext();
        await SeedCameraAsync(context);
        await SeedParticipantAsync(context);

        var createdAt = new DateTime(2026, 12, 1, 10, 30, 0, DateTimeKind.Utc);
        var updatedAt = new DateTime(2026, 12, 2, 12, 45, 0, DateTimeKind.Utc);

        var incident = new Incident
        {
            EventId = Guid.NewGuid(),
            CameraId = 1,
            ParticipantId = 1,
            EventType = "Vaping",
            Status = IncidentStatus.Confirmed,
            IdentityStatus = IdentityStatus.MatchedCandidate,
            ReviewStatus = ReviewStatus.Reviewed,
            ConfidenceScore = 0.9123m,
            CreatedAt = createdAt,
            UpdatedAt = updatedAt
        };

        context.Incidents.Add(incident);
        await context.SaveChangesAsync();

        var result = await new IncidentService(context)
            .GetIncidentByIdAsync(incident.IncidentId);

        Assert.NotNull(result);
        Assert.Equal(incident.IncidentId, result.IncidentId);
        Assert.Equal(incident.EventId, result.EventId);
        Assert.Equal(1, result.CameraId);
        Assert.Equal(1, result.ParticipantId);
        Assert.Equal("Vaping", result.EventType);
        Assert.Equal(IncidentStatus.Confirmed, result.Status);
        Assert.Equal(IdentityStatus.MatchedCandidate, result.IdentityStatus);
        Assert.Equal(ReviewStatus.Reviewed, result.ReviewStatus);
        Assert.Equal(0.9123m, result.ConfidenceScore);
        Assert.Equal(createdAt, result.CreatedAt);
        Assert.Equal(updatedAt, result.UpdatedAt);
    }

    [Fact]
    public async Task GetAllIncidentsAsync_MapsNullOptionalProperties()
    {
        await using var context = CreateContext();
        await SeedCameraAsync(context);

        var incident = new Incident
        {
            EventId = Guid.NewGuid(),
            CameraId = 1,
            ParticipantId = null,
            EventType = "Smoking",
            Status = IncidentStatus.Rejected,
            IdentityStatus = IdentityStatus.InsufficientQuality,
            ReviewStatus = ReviewStatus.InReview,
            ConfidenceScore = null
        };

        context.Incidents.Add(incident);
        await context.SaveChangesAsync();

        var result = await new IncidentService(context).GetAllIncidentsAsync();

        var mappedIncident = Assert.Single(result);

        Assert.Null(mappedIncident.ParticipantId);
        Assert.Null(mappedIncident.ConfidenceScore);
        Assert.Equal(IncidentStatus.Rejected, mappedIncident.Status);
        Assert.Equal(IdentityStatus.InsufficientQuality, mappedIncident.IdentityStatus);
        Assert.Equal(ReviewStatus.InReview, mappedIncident.ReviewStatus);
        Assert.NotNull(mappedIncident.Evidences);
        Assert.NotNull(mappedIncident.ProcessingJobs);
    }
}
