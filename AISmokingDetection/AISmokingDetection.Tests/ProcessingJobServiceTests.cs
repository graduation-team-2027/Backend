using AISmokingDetection.Business.Services;
using AISmokingDetection.Data;
using AISmokingDetection.DTOs.ProcessingJob;
using AISmokingDetection.Entities;
using AISmokingDetection.Model;
using Microsoft.EntityFrameworkCore;

namespace AISmokingDetection.Tests;

public class ProcessingJobServiceTests
{
    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"ProcessingJobTests_{Guid.NewGuid()}")
            .Options;

        return new AppDbContext(options);
    }

    private static async Task<Incident> SeedIncidentAsync(AppDbContext context)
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
            EventType = "Smoking"
        };

        context.Incidents.Add(incident);
        await context.SaveChangesAsync();

        return incident;
    }

    private static CreateProcessingJobDto ValidDto(int? incidentId = null)
    {
        return new CreateProcessingJobDto
        {
            IncidentId = incidentId,
            ModelVersion = "1.0.0",
            DataOrigin = "camera"
        };
    }

    private static async Task<ProcessingJob> SeedJobAsync(
        AppDbContext context,
        ProcessingJobStatus status = ProcessingJobStatus.Queued)
    {
        var job = new ProcessingJob
        {
            Status = status,
            ModelVersion = "1.0.0",
            DataOrigin = "camera"
        };

        context.ProcessingJobs.Add(job);
        await context.SaveChangesAsync();

        return job;
    }

    [Fact]
    public async Task CreateJobAsync_InvalidIncidentId_ThrowsArgumentException()
    {
        await using var context = CreateContext();
        var dto = ValidDto(0);

        await Assert.ThrowsAsync<ArgumentException>(
            () => new ProcessingJobService(context).CreateJobAsync(dto));

        Assert.Empty(context.ProcessingJobs);
    }

    [Fact]
    public async Task CreateJobAsync_MissingIncident_ThrowsKeyNotFoundException()
    {
        await using var context = CreateContext();

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => new ProcessingJobService(context).CreateJobAsync(ValidDto(999)));

        Assert.Empty(context.ProcessingJobs);
    }

    [Fact]
    public async Task CreateJobAsync_WithoutIncident_CreatesQueuedJob()
    {
        await using var context = CreateContext();

        var result = await new ProcessingJobService(context)
            .CreateJobAsync(ValidDto());

        Assert.True(result.ProcessingJobId > 0);
        Assert.Null(result.IncidentId);
        Assert.Equal(ProcessingJobStatus.Queued, result.Status);
        Assert.Equal("1.0.0", result.ModelVersion);
        Assert.Equal("camera", result.DataOrigin);
        Assert.Single(context.ProcessingJobs);
    }

    [Fact]
    public async Task CreateJobAsync_WithValidIncident_CreatesQueuedJob()
    {
        await using var context = CreateContext();
        var incident = await SeedIncidentAsync(context);

        var result = await new ProcessingJobService(context)
            .CreateJobAsync(ValidDto(incident.IncidentId));

        Assert.Equal(incident.IncidentId, result.IncidentId);
        Assert.Equal(ProcessingJobStatus.Queued, result.Status);
        Assert.Single(context.ProcessingJobs);
    }

    [Fact]
    public async Task CreateJobAsync_PreservesNullableModelVersion()
    {
        await using var context = CreateContext();
        var dto = ValidDto();
        dto.ModelVersion = null;

        var result = await new ProcessingJobService(context).CreateJobAsync(dto);

        Assert.Null(result.ModelVersion);
    }

    [Fact]
    public async Task GetJobByIdAsync_ReturnsJob_WhenItExists()
    {
        await using var context = CreateContext();
        var job = await SeedJobAsync(context);

        var result = await new ProcessingJobService(context)
            .GetJobByIdAsync(job.ProcessingJobId);

        Assert.NotNull(result);
        Assert.Equal(job.ProcessingJobId, result.ProcessingJobId);
        Assert.Equal(ProcessingJobStatus.Queued, result.Status);
        Assert.Equal("1.0.0", result.ModelVersion);
        Assert.Equal("camera", result.DataOrigin);
    }

    [Fact]
    public async Task GetJobByIdAsync_ReturnsNull_WhenJobDoesNotExist()
    {
        await using var context = CreateContext();

        var result = await new ProcessingJobService(context).GetJobByIdAsync(999);

        Assert.Null(result);
    }

    [Fact]
    public async Task MarkAsProcessingAsync_QueuedJob_UpdatesStatusAndStartTime()
    {
        await using var context = CreateContext();
        var job = await SeedJobAsync(context);
        var before = DateTimeOffset.UtcNow;

        await new ProcessingJobService(context).MarkAsProcessingAsync(job.ProcessingJobId);

        var after = DateTimeOffset.UtcNow;
        var saved = await context.ProcessingJobs.SingleAsync();

        Assert.Equal(ProcessingJobStatus.Processing, saved.Status);
        Assert.NotNull(saved.StartedAtUtc);
        Assert.InRange(saved.StartedAtUtc.Value, before, after);
    }

    [Fact]
    public async Task MarkAsProcessingAsync_MissingJob_ThrowsKeyNotFoundException()
    {
        await using var context = CreateContext();

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => new ProcessingJobService(context).MarkAsProcessingAsync(999));
    }

    [Fact]
    public async Task MarkAsProcessingAsync_NonQueuedJob_ThrowsInvalidOperationException()
    {
        await using var context = CreateContext();
        var job = await SeedJobAsync(context, ProcessingJobStatus.Completed);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => new ProcessingJobService(context).MarkAsProcessingAsync(job.ProcessingJobId));
    }

    [Fact]
    public async Task CompleteJobAsync_ProcessingJob_UpdatesStatusAndCompletionTime()
    {
        await using var context = CreateContext();
        var job = await SeedJobAsync(context, ProcessingJobStatus.Processing);
        var before = DateTimeOffset.UtcNow;

        await new ProcessingJobService(context).CompleteJobAsync(job.ProcessingJobId);

        var after = DateTimeOffset.UtcNow;
        var saved = await context.ProcessingJobs.SingleAsync();

        Assert.Equal(ProcessingJobStatus.Completed, saved.Status);
        Assert.NotNull(saved.CompletedAtUtc);
        Assert.InRange(saved.CompletedAtUtc.Value, before, after);
    }

    [Fact]
    public async Task CompleteJobAsync_QueuedJob_ThrowsInvalidOperationException()
    {
        await using var context = CreateContext();
        var job = await SeedJobAsync(context);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => new ProcessingJobService(context).CompleteJobAsync(job.ProcessingJobId));

        Assert.Equal(ProcessingJobStatus.Queued, job.Status);
    }

    [Fact]
    public async Task CompleteJobAsync_MissingJob_ThrowsKeyNotFoundException()
    {
        await using var context = CreateContext();

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => new ProcessingJobService(context).CompleteJobAsync(999));
    }

    [Fact]
    public async Task FailJobAsync_ProcessingJob_UpdatesFailureDetails()
    {
        await using var context = CreateContext();
        var job = await SeedJobAsync(context, ProcessingJobStatus.Processing);
        var before = DateTimeOffset.UtcNow;

        await new ProcessingJobService(context).FailJobAsync(
            job.ProcessingJobId, "MODEL_ERROR");

        var after = DateTimeOffset.UtcNow;
        var saved = await context.ProcessingJobs.SingleAsync();

        Assert.Equal(ProcessingJobStatus.Failed, saved.Status);
        Assert.Equal("MODEL_ERROR", saved.ErrorCode);
        Assert.NotNull(saved.CompletedAtUtc);
        Assert.InRange(saved.CompletedAtUtc.Value, before, after);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t")]
    public async Task FailJobAsync_EmptyErrorCode_ThrowsArgumentException(string errorCode)
    {
        await using var context = CreateContext();
        var job = await SeedJobAsync(context, ProcessingJobStatus.Processing);

        await Assert.ThrowsAsync<ArgumentException>(
            () => new ProcessingJobService(context).FailJobAsync(
                job.ProcessingJobId, errorCode));

        Assert.Equal(ProcessingJobStatus.Processing, job.Status);
        Assert.Null(job.ErrorCode);
    }

    [Fact]
    public async Task FailJobAsync_QueuedJob_ThrowsInvalidOperationException()
    {
        await using var context = CreateContext();
        var job = await SeedJobAsync(context);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => new ProcessingJobService(context).FailJobAsync(
                job.ProcessingJobId, "MODEL_ERROR"));

        Assert.Equal(ProcessingJobStatus.Queued, job.Status);
    }

    [Fact]
    public async Task FailJobAsync_MissingJob_ThrowsKeyNotFoundException()
    {
        await using var context = CreateContext();

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => new ProcessingJobService(context).FailJobAsync(999, "MODEL_ERROR"));
    }
}
