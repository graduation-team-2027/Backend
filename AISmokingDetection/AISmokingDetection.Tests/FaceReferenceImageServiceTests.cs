using AISmokingDetection.Business.Services;
using AISmokingDetection.Business.Interfaces;
using AISmokingDetection.Data;
using AISmokingDetection.Entities;
using Microsoft.EntityFrameworkCore;

namespace AISmokingDetection.Tests;

public class FaceReferenceImageServiceTests
{
    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"FaceReferenceImageTests_{Guid.NewGuid()}")
            .Options;

        return new AppDbContext(options);
    }

    private static async Task<FaceReferenceMetadata> SeedReferenceAsync(
        AppDbContext context,
        EnrollmentStatus status = EnrollmentStatus.Pending,
        bool referenceIsActive = true,
        bool participantIsActive = true)
    {
        var participant = new Participant
        {
            FullName = "Test Participant",
            ParticipantCode = $"TEST-{Guid.NewGuid():N}",
            IsActive = participantIsActive
        };

        var reference = new FaceReferenceMetadata
        {
            Participant = participant,
            StorageKey = "test-face-reference.jpg",
            Status = status,
            IsActive = referenceIsActive
        };

        context.Participants.Add(participant);
        context.FaceReferenceMetadata.Add(reference);
        await context.SaveChangesAsync();

        return reference;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task CopyEnrollmentImageToAsync_InvalidId_ThrowsArgumentOutOfRangeException(
        int id)
    {
        await using var context = CreateContext();
        var storage = new FakeFileStorageService();
        var destination = new MemoryStream();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => new FaceReferenceImageService(context, storage)
                .CopyEnrollmentImageToAsync(id, destination, CancellationToken.None));

        Assert.False(storage.CopyCalled);
    }

    [Fact]
    public async Task CopyEnrollmentImageToAsync_NullDestination_ThrowsArgumentNullException()
    {
        await using var context = CreateContext();
        var storage = new FakeFileStorageService();

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => new FaceReferenceImageService(context, storage)
                .CopyEnrollmentImageToAsync(1, null!, CancellationToken.None));

        Assert.False(storage.CopyCalled);
    }

    [Fact]
    public async Task CopyEnrollmentImageToAsync_NonWritableDestination_ThrowsArgumentException()
    {
        await using var context = CreateContext();
        var storage = new FakeFileStorageService();
        using var destination = new MemoryStream(new byte[10], writable: false);

        await Assert.ThrowsAsync<ArgumentException>(
            () => new FaceReferenceImageService(context, storage)
                .CopyEnrollmentImageToAsync(1, destination, CancellationToken.None));

        Assert.False(storage.CopyCalled);
    }

    [Fact]
    public async Task CopyEnrollmentImageToAsync_MissingReference_ThrowsKeyNotFoundException()
    {
        await using var context = CreateContext();
        var storage = new FakeFileStorageService();

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => new FaceReferenceImageService(context, storage)
                .CopyEnrollmentImageToAsync(999, new MemoryStream(), CancellationToken.None));

        Assert.False(storage.CopyCalled);
    }

    [Fact]
    public async Task CopyEnrollmentImageToAsync_InactiveReference_ThrowsInvalidOperationException()
    {
        await using var context = CreateContext();
        var reference = await SeedReferenceAsync(
            context, referenceIsActive: false);
        var storage = new FakeFileStorageService();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => new FaceReferenceImageService(context, storage)
                .CopyEnrollmentImageToAsync(
                    reference.FaceReferenceMetadataId,
                    new MemoryStream(),
                    CancellationToken.None));

        Assert.False(storage.CopyCalled);
    }

    [Fact]
    public async Task CopyEnrollmentImageToAsync_InactiveParticipant_ThrowsInvalidOperationException()
    {
        await using var context = CreateContext();
        var reference = await SeedReferenceAsync(
            context, participantIsActive: false);
        var storage = new FakeFileStorageService();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => new FaceReferenceImageService(context, storage)
                .CopyEnrollmentImageToAsync(
                    reference.FaceReferenceMetadataId,
                    new MemoryStream(),
                    CancellationToken.None));

        Assert.False(storage.CopyCalled);
    }

    [Fact]
    public async Task CopyEnrollmentImageToAsync_ReadyReference_ThrowsInvalidOperationException()
    {
        await using var context = CreateContext();
        var reference = await SeedReferenceAsync(
            context, EnrollmentStatus.Ready);
        var storage = new FakeFileStorageService();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => new FaceReferenceImageService(context, storage)
                .CopyEnrollmentImageToAsync(
                    reference.FaceReferenceMetadataId,
                    new MemoryStream(),
                    CancellationToken.None));

        Assert.False(storage.CopyCalled);
    }

    [Fact]
    public async Task CopyReadyGalleryImageToAsync_RevokedReference_ThrowsInvalidOperationException()
    {
        await using var context = CreateContext();
        var reference = await SeedReferenceAsync(
            context, EnrollmentStatus.Revoked);
        var storage = new FakeFileStorageService();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => new FaceReferenceImageService(context, storage)
                .CopyReadyGalleryImageToAsync(
                    reference.FaceReferenceMetadataId,
                    new MemoryStream(),
                    CancellationToken.None));

        Assert.False(storage.CopyCalled);
    }
    [Fact]
    public async Task CopyReadyGalleryImageToAsync_PendingReference_ThrowsInvalidOperationException()
    {
        await using var context = CreateContext();
        var reference = await SeedReferenceAsync(
            context, EnrollmentStatus.Pending);
        var storage = new FakeFileStorageService();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => new FaceReferenceImageService(context, storage)
                .CopyReadyGalleryImageToAsync(
                    reference.FaceReferenceMetadataId,
                    new MemoryStream(),
                    CancellationToken.None));

        Assert.False(storage.CopyCalled);
    }

    [Fact]
    public async Task CopyEnrollmentImageToAsync_ValidPendingReference_CopiesImage()
    {
        await using var context = CreateContext();
        var reference = await SeedReferenceAsync(
            context, EnrollmentStatus.Pending);
        var storage = new FakeFileStorageService();
        using var destination = new MemoryStream();

        await new FaceReferenceImageService(context, storage)
            .CopyEnrollmentImageToAsync(
                reference.FaceReferenceMetadataId,
                destination,
                CancellationToken.None);

        Assert.True(storage.CopyCalled);
        Assert.Equal(reference.StorageKey, storage.LastStorageKey);
        Assert.Equal("test-image-content", System.Text.Encoding.UTF8.GetString(
            destination.ToArray()));
    }

    [Fact]
    public async Task CopyReadyGalleryImageToAsync_ValidReadyReference_CopiesImage()
    {
        await using var context = CreateContext();
        var reference = await SeedReferenceAsync(
            context, EnrollmentStatus.Ready);
        var storage = new FakeFileStorageService();
        using var destination = new MemoryStream();

        await new FaceReferenceImageService(context, storage)
            .CopyReadyGalleryImageToAsync(
                reference.FaceReferenceMetadataId,
                destination,
                CancellationToken.None);

        Assert.True(storage.CopyCalled);
        Assert.Equal(reference.StorageKey, storage.LastStorageKey);
        Assert.Equal("test-image-content", System.Text.Encoding.UTF8.GetString(
            destination.ToArray()));
    }

    [Fact]
    public async Task CopyEnrollmentImageToAsync_ForwardsCancellationToken()
    {
        await using var context = CreateContext();
        var reference = await SeedReferenceAsync(context);
        var storage = new FakeFileStorageService();
        using var destination = new MemoryStream();
        using var cancellationSource = new CancellationTokenSource();

        await new FaceReferenceImageService(context, storage)
            .CopyEnrollmentImageToAsync(
                reference.FaceReferenceMetadataId,
                destination,
                cancellationSource.Token);

        Assert.Equal(cancellationSource.Token, storage.LastCancellationToken);
    }

    private sealed class FakeFileStorageService : IFileStorageService
    {
        public bool CopyCalled { get; private set; }
        public string? LastStorageKey { get; private set; }
        public CancellationToken LastCancellationToken { get; private set; }

        public Task UploadAsync(
            string storageKey,
            Stream content,
            string contentType,
            long maxBytes,
            CancellationToken cancellationToken)
        {
            throw new NotImplementedException();
        }

        public async Task CopyToAsync(
            string storageKey,
            Stream destination,
            CancellationToken cancellationToken)
        {
            CopyCalled = true;
            LastStorageKey = storageKey;
            LastCancellationToken = cancellationToken;

            var bytes = System.Text.Encoding.UTF8.GetBytes("test-image-content");
            await destination.WriteAsync(bytes, cancellationToken);
        }

        public Task DeleteAsync(
            string storageKey,
            CancellationToken cancellationToken)
        {
            throw new NotImplementedException();
        }
    }
}
