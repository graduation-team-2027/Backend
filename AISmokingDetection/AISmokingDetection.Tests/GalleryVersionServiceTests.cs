using AISmokingDetection.Business.Services;
using AISmokingDetection.Data;
using AISmokingDetection.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace AISmokingDetection.Tests;

[CollectionDefinition("Gallery SQL Server", DisableParallelization = true)]
public class GallerySqlServerCollection
{
}

[Collection("Gallery SQL Server")]
public class GalleryVersionServiceTests
{
    private const string ConnectionString =
        "Server=(localdb)\\MSSQLLocalDB;Database=AISmokingDetection_GalleryTests;Trusted_Connection=True;TrustServerCertificate=True;";

    public GalleryVersionServiceTests()
    {
        using var context = CreateContext();

        context.Database.ExecuteSqlRaw(
            "DELETE FROM dbo.GalleryBuilds; " +
            "UPDATE dbo.GalleryStates SET " +
            "DesiredVersion = 0, AppliedVersion = NULL, " +
            "LastBuildCompletedAtUtc = NULL, " +
            "LastUpdatedAtUtc = SYSUTCDATETIME() " +
            "WHERE GalleryStateId = 1;");
    }

    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(ConnectionString)
            .Options;

        return new AppDbContext(options);
    }

    [Fact]
    public async Task GetStateAsync_ReturnsCurrentGalleryState()
    {
        using var context = CreateContext();
        var service = new GalleryVersionService(context);

        var result = await service.GetStateAsync(CancellationToken.None);

        Assert.Equal(0, result.DesiredVersion);
        Assert.Null(result.AppliedVersion);
        Assert.Null(result.LastBuildCompletedAtUtc);
    }

    [Fact]
    public async Task IncrementDesiredVersionAsync_IncrementsVersion()
    {
        using var context = CreateContext();
        var service = new GalleryVersionService(context);

        await service.IncrementDesiredVersionAsync(CancellationToken.None);
        await service.IncrementDesiredVersionAsync(CancellationToken.None);

        var result = await service.GetStateAsync(CancellationToken.None);

        Assert.Equal(2, result.DesiredVersion);
    }

    [Fact]
    public async Task StartBuildAsync_CreatesProcessingBuild()
    {
        using var context = CreateContext();
        var service = new GalleryVersionService(context);

        await service.IncrementDesiredVersionAsync(CancellationToken.None);

        var result = await service.StartBuildAsync(
            "model-v1",
            CancellationToken.None);

        Assert.True(result.GalleryBuildId > 0);
        Assert.Equal(1, result.Version);
        Assert.Equal("model-v1", result.ModelVersion);
        Assert.Equal(GalleryBuildStatus.Processing, result.Status);
        Assert.NotEqual(Guid.Empty, result.LeaseToken);
        Assert.True(result.LeaseExpiresAtUtc > result.StartedAtUtc);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task StartBuildAsync_RejectsBlankModelVersion(string modelVersion)
    {
        using var context = CreateContext();
        var service = new GalleryVersionService(context);

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.StartBuildAsync(modelVersion, CancellationToken.None));
    }

    [Fact]
    public async Task StartBuildAsync_RejectsModelVersionLongerThan200Characters()
    {
        using var context = CreateContext();
        var service = new GalleryVersionService(context);

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.StartBuildAsync(
                new string('A', 201),
                CancellationToken.None));
    }

    [Fact]
    public async Task StartBuildAsync_RejectsAnotherActiveBuild()
    {
        using var context = CreateContext();
        var service = new GalleryVersionService(context);

        await service.StartBuildAsync("model-v1", CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.StartBuildAsync("model-v2", CancellationToken.None));
    }

    [Fact]
    public async Task StartBuildAsync_ReplacesExpiredBuildLease()
    {
        int firstBuildId;

        using (var startContext = CreateContext())
        {
            var service = new GalleryVersionService(startContext);

            var firstBuild = await service.StartBuildAsync(
                "model-v1",
                CancellationToken.None);

            firstBuildId = firstBuild.GalleryBuildId;
        }

        using (var expiryContext = CreateContext())
        {
            await expiryContext.GalleryBuilds
                .Where(g => g.GalleryBuildId == firstBuildId)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(
                        g => g.LeaseExpiresAtUtc,
                        DateTime.UtcNow.AddMinutes(-1)));
        }

        using (var replacementContext = CreateContext())
        {
            var service = new GalleryVersionService(replacementContext);

            var secondBuild = await service.StartBuildAsync(
                "model-v2",
                CancellationToken.None);

            Assert.NotEqual(firstBuildId, secondBuild.GalleryBuildId);
            Assert.Equal(GalleryBuildStatus.Processing, secondBuild.Status);

            var expiredBuild = await replacementContext.GalleryBuilds
                .AsNoTracking()
                .SingleAsync(g => g.GalleryBuildId == firstBuildId);

            Assert.Equal(GalleryBuildStatus.Failed, expiredBuild.Status);
            Assert.Equal("Build lease expired.", expiredBuild.ErrorMessage);
        }
    }

    [Fact]
    public async Task HeartbeatAsync_RefreshesBuildLease()
    {
        using var context = CreateContext();
        var service = new GalleryVersionService(context);

        var started = await service.StartBuildAsync(
            "model-v1",
            CancellationToken.None);

        var heartbeat = await service.HeartbeatAsync(
            started.GalleryBuildId,
            started.LeaseToken,
            CancellationToken.None);

        Assert.Equal(GalleryBuildStatus.Processing, heartbeat.Status);
        Assert.True(heartbeat.LastHeartbeatAtUtc >= started.LastHeartbeatAtUtc);
        Assert.True(heartbeat.LeaseExpiresAtUtc > started.LeaseExpiresAtUtc);
        Assert.Equal(started.LeaseToken, heartbeat.LeaseToken);
    }

    [Fact]
    public async Task HeartbeatAsync_RejectsInvalidLeaseToken()
    {
        using var context = CreateContext();
        var service = new GalleryVersionService(context);

        var started = await service.StartBuildAsync(
            "model-v1",
            CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.HeartbeatAsync(
                started.GalleryBuildId,
                Guid.NewGuid(),
                CancellationToken.None));
    }

    [Fact]
    public async Task CompleteBuildAsync_SuccessUpdatesAppliedVersion()
    {
        using var context = CreateContext();
        var service = new GalleryVersionService(context);

        await service.IncrementDesiredVersionAsync(CancellationToken.None);

        var started = await service.StartBuildAsync(
            "model-v1",
            CancellationToken.None);

        var completed = await service.CompleteBuildAsync(
            started.GalleryBuildId,
            started.LeaseToken,
            true,
            null,
            CancellationToken.None);

        var state = await service.GetStateAsync(CancellationToken.None);

        Assert.Equal(GalleryBuildStatus.Completed, completed.Status);
        Assert.NotNull(completed.CompletedAtUtc);
        Assert.Null(completed.ErrorMessage);
        Assert.Equal(1, state.AppliedVersion);
        Assert.NotNull(state.LastBuildCompletedAtUtc);
    }

    [Fact]
    public async Task CompleteBuildAsync_FailureDoesNotUpdateAppliedVersion()
    {
        using var context = CreateContext();
        var service = new GalleryVersionService(context);

        await service.IncrementDesiredVersionAsync(CancellationToken.None);

        var started = await service.StartBuildAsync(
            "model-v1",
            CancellationToken.None);

        var completed = await service.CompleteBuildAsync(
            started.GalleryBuildId,
            started.LeaseToken,
            false,
            "  Build failed  ",
            CancellationToken.None);

        var state = await service.GetStateAsync(CancellationToken.None);

        Assert.Equal(GalleryBuildStatus.Failed, completed.Status);
        Assert.Equal("Build failed", completed.ErrorMessage);
        Assert.NotNull(completed.CompletedAtUtc);
        Assert.Null(state.AppliedVersion);
        Assert.NotNull(state.LastBuildCompletedAtUtc);
    }
    [Fact]
    public async Task HeartbeatAsync_RejectsExpiredLease()
    {
        using var context = CreateContext();
        var service = new GalleryVersionService(context);

        var started = await service.StartBuildAsync(
            "model-v1",
            CancellationToken.None);

        await context.GalleryBuilds
            .Where(g => g.GalleryBuildId == started.GalleryBuildId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(
                    g => g.LeaseExpiresAtUtc,
                    DateTime.UtcNow.AddMinutes(-1)));

        context.ChangeTracker.Clear();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.HeartbeatAsync(
                started.GalleryBuildId,
                started.LeaseToken,
                CancellationToken.None));
    }

    [Fact]
    public async Task CompleteBuildAsync_RejectsInvalidLeaseToken()
    {
        using var context = CreateContext();
        var service = new GalleryVersionService(context);

        var started = await service.StartBuildAsync(
            "model-v1",
            CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CompleteBuildAsync(
                started.GalleryBuildId,
                Guid.NewGuid(),
                true,
                null,
                CancellationToken.None));
    }

    [Fact]
    public async Task CompleteBuildAsync_RejectsExpiredLease()
    {
        using var context = CreateContext();
        var service = new GalleryVersionService(context);

        var started = await service.StartBuildAsync(
            "model-v1",
            CancellationToken.None);

        await context.GalleryBuilds
            .Where(g => g.GalleryBuildId == started.GalleryBuildId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(
                    g => g.LeaseExpiresAtUtc,
                    DateTime.UtcNow.AddMinutes(-1)));

        context.ChangeTracker.Clear();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CompleteBuildAsync(
                started.GalleryBuildId,
                started.LeaseToken,
                true,
                null,
                CancellationToken.None));
    }

    [Fact]
    public async Task CompleteBuildAsync_RejectsAlreadyCompletedBuild()
    {
        using var context = CreateContext();
        var service = new GalleryVersionService(context);

        var started = await service.StartBuildAsync(
            "model-v1",
            CancellationToken.None);

        await service.CompleteBuildAsync(
            started.GalleryBuildId,
            started.LeaseToken,
            true,
            null,
            CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CompleteBuildAsync(
                started.GalleryBuildId,
                started.LeaseToken,
                true,
                null,
                CancellationToken.None));
    }}
