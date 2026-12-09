using AISmokingDetection.DTOs.Gallery;

namespace AISmokingDetection.Business.Interfaces
{
    public interface IGalleryVersionService
    {
        Task IncrementDesiredVersionAsync(CancellationToken cancellationToken);

        Task<GalleryStateResponseDto> GetStateAsync(CancellationToken cancellationToken);

        Task<GalleryBuildResponseDto> StartBuildAsync(
            string modelVersion,
            string embeddingModelName,
            string embeddingModelVersion,
            string preprocessingVersion,
            CancellationToken cancellationToken);

        Task<GalleryBuildResponseDto> HeartbeatAsync(
            int galleryBuildId,
            Guid leaseToken,
            CancellationToken cancellationToken);

        Task<GalleryBuildResponseDto> CompleteBuildAsync(
            int galleryBuildId,
            Guid leaseToken,
            bool success,
            string? errorMessage,
            CancellationToken cancellationToken);
Task LockGalleryStateForUpdateAsync(
    CancellationToken cancellationToken);
    }
}
