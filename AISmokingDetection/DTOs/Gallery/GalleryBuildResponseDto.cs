using AISmokingDetection.Entities;

namespace AISmokingDetection.DTOs.Gallery
{
    public class GalleryBuildResponseDto
    {
        public int GalleryBuildId { get; set; }

        public long Version { get; set; }

        public string ModelVersion { get; set; } = string.Empty;


        public string EmbeddingModelName { get; set; } = string.Empty;

        public string EmbeddingModelVersion { get; set; } = string.Empty;

        public string PreprocessingVersion { get; set; } = string.Empty;
        public GalleryBuildStatus Status { get; set; }

        public DateTime StartedAtUtc { get; set; }

        public DateTime LastHeartbeatAtUtc { get; set; }

        public DateTime LeaseExpiresAtUtc { get; set; }

        public Guid LeaseToken { get; set; }

        public DateTime? CompletedAtUtc { get; set; }

        public string? ErrorMessage { get; set; }
    }
}
