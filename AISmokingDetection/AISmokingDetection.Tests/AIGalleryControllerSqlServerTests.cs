using System.Text.Json;
using AISmokingDetection.Business.Services;
using AISmokingDetection.Controllers;
using AISmokingDetection.Data;
using AISmokingDetection.Entities;
using AISmokingDetection.DTOs.Gallery;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace AISmokingDetection.Tests;

[CollectionDefinition("AI Gallery SQL Server", DisableParallelization = true)]
public class AIGallerySqlServerCollection
    : ICollectionFixture<AIGallerySqlServerFixture>
{
}

public sealed class AIGallerySqlServerFixture : IAsyncLifetime
{
    private readonly string _connectionString =
        $@"Server=(localdb)\MSSQLLocalDB;Database=AISmokingDetection_AIGalleryTests_{Guid.NewGuid():N};Trusted_Connection=True;TrustServerCertificate=True;";

    public AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(_connectionString)
            .Options;

        return new AppDbContext(options);
    }

    public async Task InitializeAsync()
    {
        await using var context = CreateContext();
        await context.Database.MigrateAsync();
    }

    public async Task ResetAsync()
    {
        await using var context = CreateContext();

        await context.GalleryBuilds.ExecuteDeleteAsync();
        await context.FaceReferenceMetadata.ExecuteDeleteAsync();
        await context.Participants.ExecuteDeleteAsync();

        var galleryStateExists = await context.GalleryStates
            .AnyAsync(g => g.GalleryStateId == 1);

        if (!galleryStateExists)
        {
            await context.Database.ExecuteSqlRawAsync("""
                SET IDENTITY_INSERT dbo.GalleryStates ON;

                INSERT INTO dbo.GalleryStates
                    (GalleryStateId, DesiredVersion, AppliedVersion,
                     LastUpdatedAtUtc, LastBuildCompletedAtUtc)
                VALUES
                    (1, 0, NULL, SYSUTCDATETIME(), NULL);

                SET IDENTITY_INSERT dbo.GalleryStates OFF;
                """);
        }

        await context.GalleryStates
            .Where(g => g.GalleryStateId == 1)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(g => g.DesiredVersion, 0L)
                .SetProperty(g => g.AppliedVersion, (long?)null)
                .SetProperty(g => g.LastBuildCompletedAtUtc, (DateTime?)null)
                .SetProperty(g => g.LastUpdatedAtUtc, DateTime.UtcNow));
    }

    public async Task DisposeAsync()
    {
        await using var context = CreateContext();
        await context.Database.EnsureDeletedAsync();
    }
}

[Collection("AI Gallery SQL Server")]
public class AIGalleryControllerSqlServerTests
{
    private const string ValidKey = "gallery-test-secret";

    private readonly AIGallerySqlServerFixture _fixture;

    public AIGalleryControllerSqlServerTests(
        AIGallerySqlServerFixture fixture)
    {
        _fixture = fixture;
    }

    private async Task<AppDbContext> PrepareAsync()
    {
        await _fixture.ResetAsync();
        return _fixture.CreateContext();
    }

    private AIGalleryController CreateController(
        AppDbContext context,
        string? providedKey = ValidKey,
        string? configuredKey = ValidKey)
    {
        var settings = new Dictionary<string, string?>
        {
            ["AI:ServiceKey"] = configuredKey
        };

        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings)
            .Build();

        var controller = new AIGalleryController(
            new GalleryVersionService(context),
            configuration,
            context);

        var httpContext = new DefaultHttpContext();

        if (providedKey != null)
        {
            httpContext.Request.Headers["X-AI-Service-Key"] = providedKey;
        }

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = httpContext
        };

        return controller;
    }


    private async Task RemoveGalleryStateAsync(AppDbContext context)
    {
        await context.GalleryStates
            .Where(g => g.GalleryStateId == 1)
            .ExecuteDeleteAsync();
    }
    private static int GetStatusCode(IActionResult result)
    {
        return result switch
        {
            ObjectResult objectResult => objectResult.StatusCode ?? 200,
            StatusCodeResult statusResult => statusResult.StatusCode,
            _ => throw new InvalidOperationException(
                $"Unexpected action result: {result.GetType().Name}")
        };
    }

    private static async Task<(int ParticipantId, int ReferenceId)> AddReferenceAsync(
        AppDbContext context,
        bool participantActive,
        bool referenceActive,
        EnrollmentStatus status)
    {
        var participant = new Participant
        {
            FullName = "Gallery Integration Test",
            ParticipantCode = $"AG-{Guid.NewGuid():N}",
            IsActive = participantActive
        };

        var reference = new FaceReferenceMetadata
        {
            Participant = participant,
            StorageKey = $"gallery-tests/{Guid.NewGuid():N}.jpg",
            IsActive = referenceActive,
            Status = status
        };

        context.Participants.Add(participant);
        context.FaceReferenceMetadata.Add(reference);
        await context.SaveChangesAsync();

        return (participant.ParticipantId, reference.FaceReferenceMetadataId);
    }

    [Fact]
    public async Task MissingServiceKey_Returns401()
    {
        await using var context = await PrepareAsync();
        var controller = CreateController(context, providedKey: null);

        var result = await controller.GetState(default);

        Assert.Equal(401, GetStatusCode(result));
    }

    [Fact]
    public async Task InvalidServiceKey_Returns401()
    {
        await using var context = await PrepareAsync();
        var controller = CreateController(context, providedKey: "wrong-key");

        var result = await controller.GetState(default);

        Assert.Equal(401, GetStatusCode(result));
    }

    [Fact]
    public async Task MissingConfiguredServiceKey_Returns503()
    {
        await using var context = await PrepareAsync();
        var controller = CreateController(context, configuredKey: null);

        var result = await controller.GetState(default);

        Assert.Equal(503, GetStatusCode(result));
    }

    [Fact]
    public async Task GetManifest_ReturnsOnlyEligibleReferences()
    {
        await using var context = await PrepareAsync();

        var eligible = await AddReferenceAsync(
            context, true, true, EnrollmentStatus.Ready);

        await AddReferenceAsync(
            context, true, true, EnrollmentStatus.Pending);

        await AddReferenceAsync(
            context, true, true, EnrollmentStatus.Failed);

        await AddReferenceAsync(
            context, true, true, EnrollmentStatus.Revoked);

        await AddReferenceAsync(
            context, false, true, EnrollmentStatus.Ready);

        await AddReferenceAsync(
            context, true, false, EnrollmentStatus.Ready);

        var controller = CreateController(context);

        var result = await controller.GetManifest(default);

        Assert.Equal(200, GetStatusCode(result));

        var response = Assert.IsType<OkObjectResult>(result);
        var json = JsonSerializer.Serialize(response.Value);
        using var document = JsonDocument.Parse(json);

        Assert.Equal(1, document.RootElement.GetProperty("count").GetInt32());

        var references = document.RootElement
            .GetProperty("references")
            .EnumerateArray()
            .ToList();

        Assert.Single(references);

        Assert.Equal(
            eligible.ReferenceId,
            references[0].GetProperty("FaceReferenceMetadataId").GetInt32());

        Assert.Equal(
            eligible.ParticipantId,
            references[0].GetProperty("ParticipantId").GetInt32());
    }

    [Fact]
    public async Task GetState_Returns200()
    {
        await using var context = await PrepareAsync();
        var controller = CreateController(context);

        var result = await controller.GetState(default);

        Assert.Equal(200, GetStatusCode(result));
        Assert.IsType<OkObjectResult>(result);
    }

    [Fact]
    public async Task StartBuild_ValidRequest_Returns201()
    {
        await using var context = await PrepareAsync();
        var controller = CreateController(context);

        var result = await controller.StartBuild(
            new StartGalleryBuildRequestDto
            {
                ModelVersion = "model-v1",
                EmbeddingModelName = "test-embedding-model",
                EmbeddingModelVersion = "embedding-v1",
                PreprocessingVersion = "preprocessing-v1"
            },
            default);

        Assert.Equal(201, GetStatusCode(result));

        var response = Assert.IsType<ObjectResult>(result);
        var build = Assert.IsType<GalleryBuildResponseDto>(response.Value);

        Assert.Equal("model-v1", build.ModelVersion);
        Assert.Equal(GalleryBuildStatus.Processing, build.Status);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task StartBuild_BlankModelVersion_Returns400(string modelVersion)
    {
        await using var context = await PrepareAsync();
        var controller = CreateController(context);

        var result = await controller.StartBuild(
            new StartGalleryBuildRequestDto
            {
                ModelVersion = modelVersion,
                EmbeddingModelName = "test-embedding-model",
                EmbeddingModelVersion = "embedding-v1",
                PreprocessingVersion = "preprocessing-v1"
            },
            default);

        Assert.Equal(400, GetStatusCode(result));
    }

    [Fact]
    public async Task StartBuild_ModelVersionOverLimit_Returns400()
    {
        await using var context = await PrepareAsync();
        var controller = CreateController(context);

        var result = await controller.StartBuild(
            new StartGalleryBuildRequestDto
            {
                ModelVersion = new string('A', 201),
                EmbeddingModelName = "test-embedding-model",
                EmbeddingModelVersion = "embedding-v1",
                PreprocessingVersion = "preprocessing-v1"
            },
            default);

        Assert.Equal(400, GetStatusCode(result));
    }

    [Fact]
    public async Task StartBuild_AnotherBuildProcessing_Returns409()
    {
        await using var context = await PrepareAsync();
        var controller = CreateController(context);

        await controller.StartBuild(
            new StartGalleryBuildRequestDto
            {
                ModelVersion = "model-v1",
                EmbeddingModelName = "test-embedding-model",
                EmbeddingModelVersion = "embedding-v1",
                PreprocessingVersion = "preprocessing-v1"
            },
            default);

        var result = await controller.StartBuild(
            new StartGalleryBuildRequestDto
            {
                ModelVersion = "model-v2",
                EmbeddingModelName = "test-embedding-model",
                EmbeddingModelVersion = "embedding-v1",
                PreprocessingVersion = "preprocessing-v1"
            },
            default);

        Assert.Equal(409, GetStatusCode(result));
    }

    [Fact]
    public async Task Heartbeat_ValidLease_Returns200()
    {
        await using var context = await PrepareAsync();
        var controller = CreateController(context);

        var startResult = await controller.StartBuild(
            new StartGalleryBuildRequestDto
            {
                ModelVersion = "model-v1",
                EmbeddingModelName = "test-embedding-model",
                EmbeddingModelVersion = "embedding-v1",
                PreprocessingVersion = "preprocessing-v1"
            },
            default);

        var build = Assert.IsType<GalleryBuildResponseDto>(
            Assert.IsType<ObjectResult>(startResult).Value);

        var result = await controller.Heartbeat(
            build.GalleryBuildId,
            new HeartbeatGalleryBuildRequestDto
            {
                LeaseToken = build.LeaseToken
            },
            default);

        Assert.Equal(200, GetStatusCode(result));
    }

    [Fact]
    public async Task Heartbeat_InvalidLeaseToken_Returns409()
    {
        await using var context = await PrepareAsync();
        var controller = CreateController(context);

        var startResult = await controller.StartBuild(
            new StartGalleryBuildRequestDto
            {
                ModelVersion = "model-v1",
                EmbeddingModelName = "test-embedding-model",
                EmbeddingModelVersion = "embedding-v1",
                PreprocessingVersion = "preprocessing-v1"
            },
            default);

        var build = Assert.IsType<GalleryBuildResponseDto>(
            Assert.IsType<ObjectResult>(startResult).Value);

        var result = await controller.Heartbeat(
            build.GalleryBuildId,
            new HeartbeatGalleryBuildRequestDto
            {
                LeaseToken = Guid.NewGuid()
            },
            default);

        Assert.Equal(409, GetStatusCode(result));
    }

    [Fact]
    public async Task CompleteBuild_Success_Returns200()
    {
        await using var context = await PrepareAsync();
        var controller = CreateController(context);

        var startResult = await controller.StartBuild(
            new StartGalleryBuildRequestDto
            {
                ModelVersion = "model-v1",
                EmbeddingModelName = "test-embedding-model",
                EmbeddingModelVersion = "embedding-v1",
                PreprocessingVersion = "preprocessing-v1"
            },
            default);

        var build = Assert.IsType<GalleryBuildResponseDto>(
            Assert.IsType<ObjectResult>(startResult).Value);

        var result = await controller.CompleteBuild(
            build.GalleryBuildId,
            new CompleteGalleryBuildRequestDto
            {
                LeaseToken = build.LeaseToken,
                Success = true
            },
            default);

        Assert.Equal(200, GetStatusCode(result));
    }

    [Fact]
    public async Task CompleteBuild_FailureWithoutErrorMessage_Returns400()
    {
        await using var context = await PrepareAsync();
        var controller = CreateController(context);

        var result = await controller.CompleteBuild(
            1,
            new CompleteGalleryBuildRequestDto
            {
                LeaseToken = Guid.NewGuid(),
                Success = false
            },
            default);

        Assert.Equal(400, GetStatusCode(result));
    }

    [Fact]
    public async Task CompleteBuild_UnknownBuild_Returns404()
    {
        await using var context = await PrepareAsync();
        var controller = CreateController(context);

        var result = await controller.CompleteBuild(
            987654321,
            new CompleteGalleryBuildRequestDto
            {
                LeaseToken = Guid.NewGuid(),
                Success = true
            },
            default);

        Assert.Equal(404, GetStatusCode(result));
    }

    [Fact]
    public async Task StartBuild_NullRequest_Returns400()
    {
        await using var context = await PrepareAsync();
        var controller = CreateController(context);

        var result = await controller.StartBuild(null!, default);

        Assert.Equal(400, GetStatusCode(result));
    }

    [Fact]
    public async Task Heartbeat_InvalidBuildId_Returns400()
    {
        await using var context = await PrepareAsync();
        var controller = CreateController(context);

        var result = await controller.Heartbeat(
            0,
            new HeartbeatGalleryBuildRequestDto
            {
                LeaseToken = Guid.NewGuid()
            },
            default);

        Assert.Equal(400, GetStatusCode(result));
    }

    [Fact]
    public async Task Heartbeat_EmptyLeaseToken_Returns400()
    {
        await using var context = await PrepareAsync();
        var controller = CreateController(context);

        var result = await controller.Heartbeat(
            1,
            new HeartbeatGalleryBuildRequestDto
            {
                LeaseToken = Guid.Empty
            },
            default);

        Assert.Equal(400, GetStatusCode(result));
    }

    [Fact]
    public async Task Heartbeat_NullRequest_Returns400()
    {
        await using var context = await PrepareAsync();
        var controller = CreateController(context);

        var result = await controller.Heartbeat(1, null!, default);

        Assert.Equal(400, GetStatusCode(result));
    }

    [Fact]
    public async Task CompleteBuild_InvalidBuildId_Returns400()
    {
        await using var context = await PrepareAsync();
        var controller = CreateController(context);

        var result = await controller.CompleteBuild(
            0,
            new CompleteGalleryBuildRequestDto
            {
                LeaseToken = Guid.NewGuid(),
                Success = true
            },
            default);

        Assert.Equal(400, GetStatusCode(result));
    }

    [Fact]
    public async Task CompleteBuild_EmptyLeaseToken_Returns400()
    {
        await using var context = await PrepareAsync();
        var controller = CreateController(context);

        var result = await controller.CompleteBuild(
            1,
            new CompleteGalleryBuildRequestDto
            {
                LeaseToken = Guid.Empty,
                Success = true
            },
            default);

        Assert.Equal(400, GetStatusCode(result));
    }

    [Fact]
    public async Task CompleteBuild_NullRequest_Returns400()
    {
        await using var context = await PrepareAsync();
        var controller = CreateController(context);

        var result = await controller.CompleteBuild(1, null!, default);

        Assert.Equal(400, GetStatusCode(result));
    }

    [Fact]
    public async Task CompleteBuild_SuccessWithErrorMessage_Returns400()
    {
        await using var context = await PrepareAsync();
        var controller = CreateController(context);

        var result = await controller.CompleteBuild(
            1,
            new CompleteGalleryBuildRequestDto
            {
                LeaseToken = Guid.NewGuid(),
                Success = true,
                ErrorMessage = "Unexpected error"
            },
            default);

        Assert.Equal(400, GetStatusCode(result));
    }

    [Fact]
    public async Task CompleteBuild_ErrorMessageOverLimit_Returns400()
    {
        await using var context = await PrepareAsync();
        var controller = CreateController(context);

        var result = await controller.CompleteBuild(
            1,
            new CompleteGalleryBuildRequestDto
            {
                LeaseToken = Guid.NewGuid(),
                Success = false,
                ErrorMessage = new string('E', 2001)
            },
            default);

        Assert.Equal(400, GetStatusCode(result));
    }

    [Fact]
    public async Task CompleteBuild_FailedBuildWithErrorMessage_Returns200()
    {
        await using var context = await PrepareAsync();
        var controller = CreateController(context);

        var startResult = await controller.StartBuild(
            new StartGalleryBuildRequestDto
            {
                ModelVersion = "model-v1",
                EmbeddingModelName = "test-embedding-model",
                EmbeddingModelVersion = "embedding-v1",
                PreprocessingVersion = "preprocessing-v1"
            },
            default);

        var build = Assert.IsType<GalleryBuildResponseDto>(
            Assert.IsType<ObjectResult>(startResult).Value);

        var result = await controller.CompleteBuild(
            build.GalleryBuildId,
            new CompleteGalleryBuildRequestDto
            {
                LeaseToken = build.LeaseToken,
                Success = false,
                ErrorMessage = "Gallery generation failed."
            },
            default);

        Assert.Equal(200, GetStatusCode(result));
    }

    [Fact]
    public async Task GetState_MissingGalleryState_Returns503()
    {
        await using var context = await PrepareAsync();
        await RemoveGalleryStateAsync(context);

        var controller = CreateController(context);

        var result = await controller.GetState(default);

        Assert.Equal(503, GetStatusCode(result));
    }

    [Fact]
    public async Task StartBuild_MissingGalleryState_Returns503()
    {
        await using var context = await PrepareAsync();
        await RemoveGalleryStateAsync(context);

        var controller = CreateController(context);

        var result = await controller.StartBuild(
            new StartGalleryBuildRequestDto
            {
                ModelVersion = "model-v1",
                EmbeddingModelName = "test-embedding-model",
                EmbeddingModelVersion = "embedding-v1",
                PreprocessingVersion = "preprocessing-v1"
            },
            default);

        Assert.Equal(503, GetStatusCode(result));
    }

    [Fact]
    public async Task CompleteBuild_InvalidLeaseToken_Returns409()
    {
        await using var context = await PrepareAsync();
        var controller = CreateController(context);

        var startResult = await controller.StartBuild(
            new StartGalleryBuildRequestDto
            {
                ModelVersion = "model-v1",
                EmbeddingModelName = "test-embedding-model",
                EmbeddingModelVersion = "embedding-v1",
                PreprocessingVersion = "preprocessing-v1"
            },
            default);

        var build = Assert.IsType<GalleryBuildResponseDto>(
            Assert.IsType<ObjectResult>(startResult).Value);

        var result = await controller.CompleteBuild(
            build.GalleryBuildId,
            new CompleteGalleryBuildRequestDto
            {
                LeaseToken = Guid.NewGuid(),
                Success = true
            },
            default);

        Assert.Equal(409, GetStatusCode(result));
    }
    [Fact]
    public async Task Heartbeat_MissingGalleryState_Returns503()
    {
        await using var context = await PrepareAsync();
        await RemoveGalleryStateAsync(context);

        var controller = CreateController(context);

        var result = await controller.Heartbeat(
            1,
            new HeartbeatGalleryBuildRequestDto
            {
                LeaseToken = Guid.NewGuid()
            },
            default);

        Assert.Equal(503, GetStatusCode(result));
    }

    [Fact]
    public async Task CompleteBuild_MissingGalleryState_Returns503()
    {
        await using var context = await PrepareAsync();
        await RemoveGalleryStateAsync(context);

        var controller = CreateController(context);

        var result = await controller.CompleteBuild(
            1,
            new CompleteGalleryBuildRequestDto
            {
                LeaseToken = Guid.NewGuid(),
                Success = true
            },
            default);

        Assert.Equal(503, GetStatusCode(result));
    }
    [Fact]
    public async Task GetManifest_MissingServiceKey_Returns401()
    {
        await using var context = await PrepareAsync();
        var controller = CreateController(context, providedKey: null);

        var result = await controller.GetManifest(default);

        Assert.Equal(401, GetStatusCode(result));
    }

    [Fact]
    public async Task StartBuild_MissingServiceKey_Returns401()
    {
        await using var context = await PrepareAsync();
        var controller = CreateController(context, providedKey: null);

        var result = await controller.StartBuild(
            new StartGalleryBuildRequestDto
            {
                ModelVersion = "model-v1",
                EmbeddingModelName = "test-embedding-model",
                EmbeddingModelVersion = "embedding-v1",
                PreprocessingVersion = "preprocessing-v1"
            },
            default);

        Assert.Equal(401, GetStatusCode(result));
    }

    [Fact]
    public async Task Heartbeat_MissingServiceKey_Returns401()
    {
        await using var context = await PrepareAsync();
        var controller = CreateController(context, providedKey: null);

        var result = await controller.Heartbeat(
            1,
            new HeartbeatGalleryBuildRequestDto
            {
                LeaseToken = Guid.NewGuid()
            },
            default);

        Assert.Equal(401, GetStatusCode(result));
    }

    [Fact]
    public async Task CompleteBuild_MissingServiceKey_Returns401()
    {
        await using var context = await PrepareAsync();
        var controller = CreateController(context, providedKey: null);

        var result = await controller.CompleteBuild(
            1,
            new CompleteGalleryBuildRequestDto
            {
                LeaseToken = Guid.NewGuid(),
                Success = true
            },
            default);

        Assert.Equal(401, GetStatusCode(result));
    }
}
