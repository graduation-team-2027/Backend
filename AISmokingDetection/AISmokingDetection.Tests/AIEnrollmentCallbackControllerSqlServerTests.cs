using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AISmokingDetection.Business.Services;
using AISmokingDetection.Controllers;
using AISmokingDetection.Data;
using AISmokingDetection.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace AISmokingDetection.Tests;

[CollectionDefinition("Callback SQL Server", DisableParallelization = true)]
public class CallbackSqlServerCollection
    : ICollectionFixture<CallbackSqlServerFixture>
{
}

public sealed class CallbackSqlServerFixture : IAsyncLifetime
{
    private readonly string _connectionString =
        $@"Server=(localdb)\MSSQLLocalDB;Database=AISmokingDetection_CallbackTests_{Guid.NewGuid():N};Trusted_Connection=True;TrustServerCertificate=True;";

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

    public async Task DisposeAsync()
    {
        await using var context = CreateContext();
        await context.Database.EnsureDeletedAsync();
    }
}

[Collection("Callback SQL Server")]
public class AIEnrollmentCallbackControllerSqlServerTests
{
    private const string ValidKey = "callback-test-secret";

    private readonly CallbackSqlServerFixture _fixture;

    public AIEnrollmentCallbackControllerSqlServerTests(
        CallbackSqlServerFixture fixture)
    {
        _fixture = fixture;
    }

    private async Task<(int ParticipantId, int ReferenceId)> SeedAsync(
        bool participantActive = true,
        bool referenceActive = true,
        EnrollmentStatus status = EnrollmentStatus.Pending)
    {
        await using var context = _fixture.CreateContext();

        var participant = new Participant
        {
            FullName = "Callback Integration Test",
            ParticipantCode = $"CB-{Guid.NewGuid():N}",
            IsActive = participantActive
        };

        var reference = new FaceReferenceMetadata
        {
            Participant = participant,
            StorageKey = $"callback-tests/{Guid.NewGuid():N}.jpg",
            IsActive = referenceActive,
            Status = status
        };

        context.Participants.Add(participant);
        context.FaceReferenceMetadata.Add(reference);

        await context.SaveChangesAsync();

        return (participant.ParticipantId, reference.FaceReferenceMetadataId);
    }

    private async Task<long> GetDesiredVersionAsync()
    {
        await using var context = _fixture.CreateContext();

        var state = await context.GalleryStates
            .SingleAsync(g => g.GalleryStateId == 1);

        return state.DesiredVersion;
    }

    private async Task<EnrollmentStatus> GetReferenceStatusAsync(int id)
    {
        await using var context = _fixture.CreateContext();

        return await context.FaceReferenceMetadata
            .Where(r => r.FaceReferenceMetadataId == id)
            .Select(r => r.Status)
            .SingleAsync();
    }

    private async Task<IActionResult> SendAsync(
        int id,
        bool success,
        string? reason = null,
        string? providedKey = ValidKey,
        string? configuredKey = ValidKey)
    {
        await using var context = _fixture.CreateContext();

        var settings = new Dictionary<string, string?>
        {
            ["AI:CallbackKey"] = configuredKey
        };

        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings)
            .Build();

        var service = new GalleryVersionService(context);

        var controller = new AIEnrollmentCallbackController(
            context,
            configuration,
            service);

        var httpContext = new DefaultHttpContext();

        if (providedKey != null)
        {
            httpContext.Request.Headers["X-AI-Callback-Key"] = providedKey;
        }

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = httpContext
        };

        return await controller.ReceiveEnrollmentResult(
            new EnrollmentCallbackRequest
            {
                FaceReferenceMetadataId = id,
                Success = success,
                FailureReason = reason
            },
            default);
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

    [Fact]
    public async Task MissingCallbackKey_Returns401()
    {
        var (_, id) = await SeedAsync();

        var result = await SendAsync(id, true, providedKey: null);

        Assert.Equal(401, GetStatusCode(result));
    }

    [Fact]
    public async Task InvalidCallbackKey_Returns401()
    {
        var (_, id) = await SeedAsync();

        var result = await SendAsync(id, true, providedKey: "wrong-key");

        Assert.Equal(401, GetStatusCode(result));
    }

    [Fact]
    public async Task MissingConfiguredKey_Returns503()
    {
        var (_, id) = await SeedAsync();

        var result = await SendAsync(id, true, configuredKey: null);

        Assert.Equal(503, GetStatusCode(result));
    }

    [Fact]
    public async Task InvalidReferenceId_Returns400()
    {
        var result = await SendAsync(0, true);

        Assert.Equal(400, GetStatusCode(result));
    }

    [Fact]
    public async Task FailureWithoutReason_Returns400()
    {
        var (_, id) = await SeedAsync();

        var result = await SendAsync(id, false);

        Assert.Equal(400, GetStatusCode(result));
    }

    [Fact]
    public async Task FailureReasonOverLimit_Returns400()
    {
        var (_, id) = await SeedAsync();

        var result = await SendAsync(id, false, new string('x', 1001));

        Assert.Equal(400, GetStatusCode(result));
    }

    [Fact]
    public async Task SuccessfulEnrollment_SetsReadyAndIncrementsGalleryVersion()
    {
        var (_, id) = await SeedAsync();
        var before = await GetDesiredVersionAsync();

        var result = await SendAsync(id, true);

        Assert.Equal(200, GetStatusCode(result));
        Assert.Equal(EnrollmentStatus.Ready, await GetReferenceStatusAsync(id));
        Assert.Equal(before + 1, await GetDesiredVersionAsync());
    }

    [Fact]
    public async Task FailedEnrollment_SetsFailedWithoutIncrementingGalleryVersion()
    {
        var (_, id) = await SeedAsync();
        var before = await GetDesiredVersionAsync();

        var result = await SendAsync(id, false, "Face quality is too low.");

        Assert.Equal(200, GetStatusCode(result));
        Assert.Equal(EnrollmentStatus.Failed, await GetReferenceStatusAsync(id));
        Assert.Equal(before, await GetDesiredVersionAsync());
    }

    [Fact]
    public async Task RepeatedSuccessfulCallback_IsIdempotent()
    {
        var (_, id) = await SeedAsync();
        var before = await GetDesiredVersionAsync();

        var first = await SendAsync(id, true);
        var second = await SendAsync(id, true);

        Assert.Equal(200, GetStatusCode(first));
        Assert.Equal(200, GetStatusCode(second));
        Assert.Equal(EnrollmentStatus.Ready, await GetReferenceStatusAsync(id));
        Assert.Equal(before + 1, await GetDesiredVersionAsync());
    }

    [Fact]
    public async Task RepeatedFailedCallback_IsIdempotent()
    {
        var (_, id) = await SeedAsync();
        var before = await GetDesiredVersionAsync();

        var first = await SendAsync(id, false, "Enrollment failed.");
        var second = await SendAsync(id, false, "Enrollment failed.");

        Assert.Equal(200, GetStatusCode(first));
        Assert.Equal(200, GetStatusCode(second));
        Assert.Equal(EnrollmentStatus.Failed, await GetReferenceStatusAsync(id));
        Assert.Equal(before, await GetDesiredVersionAsync());
    }

    [Fact]
    public async Task ConflictingCallback_Returns409()
    {
        var (_, id) = await SeedAsync();

        var first = await SendAsync(id, false, "Enrollment failed.");
        var second = await SendAsync(id, true);

        Assert.Equal(200, GetStatusCode(first));
        Assert.Equal(409, GetStatusCode(second));
        Assert.Equal(EnrollmentStatus.Failed, await GetReferenceStatusAsync(id));
    }

    [Fact]
    public async Task MissingReference_Returns404()
    {
        var result = await SendAsync(987654321, true);

        Assert.Equal(404, GetStatusCode(result));
    }

    [Fact]
    public async Task RevokedReference_Returns409()
    {
        var (_, id) = await SeedAsync(status: EnrollmentStatus.Revoked);

        var result = await SendAsync(id, true);

        Assert.Equal(409, GetStatusCode(result));
        Assert.Equal(EnrollmentStatus.Revoked, await GetReferenceStatusAsync(id));
    }

    [Fact]
    public async Task InactiveReference_Returns409()
    {
        var (_, id) = await SeedAsync(referenceActive: false);

        var result = await SendAsync(id, true);

        Assert.Equal(409, GetStatusCode(result));
        Assert.Equal(EnrollmentStatus.Pending, await GetReferenceStatusAsync(id));
    }

    [Fact]
    public async Task InactiveParticipant_Returns409AndKeepsReferencePending()
    {
        var (_, id) = await SeedAsync(participantActive: false);
        var before = await GetDesiredVersionAsync();

        var result = await SendAsync(id, true);

        Assert.Equal(409, GetStatusCode(result));
        Assert.Equal(EnrollmentStatus.Pending, await GetReferenceStatusAsync(id));
        Assert.Equal(before, await GetDesiredVersionAsync());
    }
}
