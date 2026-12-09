using AISmokingDetection.Business.Interfaces;
using AISmokingDetection.Controllers;
using AISmokingDetection.Data;
using AISmokingDetection.DTOs.Gallery;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace AISmokingDetection.Tests;

public class FaceReferenceControllerTests
{
    [Fact]
    public async Task UploadFaceReference_NonexistentParticipant_Returns404()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"FaceReferenceTests_{Guid.NewGuid():N}")
            .Options;

        await using var context = new AppDbContext(options);

        var storage = new FakeFileStorageService();
        var gallery = new FakeGalleryVersionService();

        var controller = new FaceReferenceController(
            context,
            storage,
            gallery,
            NullLogger<FaceReferenceController>.Instance);

        using var stream = new MemoryStream(new byte[] { 1 });

        IFormFile image = new FormFile(
            stream, 0, stream.Length, "image", "test.jpg")
        {
            Headers = new HeaderDictionary(),
            ContentType = "image/jpeg"
        };

        var result = await controller.UploadFaceReference(
            999999, image, CancellationToken.None);

        Assert.IsType<NotFoundObjectResult>(result);
        Assert.Empty(await context.FaceReferenceMetadata.ToListAsync());
        Assert.False(storage.UploadCalled);
    }

    private sealed class FakeFileStorageService : IFileStorageService
    {
        public bool UploadCalled { get; private set; }

        public Task UploadAsync(
            string storageKey, Stream content, string contentType,
            long maxBytes, CancellationToken cancellationToken)
        {
            UploadCalled = true;
            throw new InvalidOperationException("Storage should not be called.");
        }

        public Task CopyToAsync(
            string storageKey, Stream destination,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task DeleteAsync(
            string storageKey, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class FakeGalleryVersionService : IGalleryVersionService
    {
        public Task LockGalleryStateForUpdateAsync(
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task IncrementDesiredVersionAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<GalleryStateResponseDto> GetStateAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<GalleryBuildResponseDto> StartBuildAsync(
            string modelVersion,
            string embeddingModelName,
            string embeddingModelVersion,
            string preprocessingVersion,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<GalleryBuildResponseDto> HeartbeatAsync(
            int galleryBuildId, Guid leaseToken, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<GalleryBuildResponseDto> CompleteBuildAsync(
            int galleryBuildId, Guid leaseToken, bool success,
            string? errorMessage, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
