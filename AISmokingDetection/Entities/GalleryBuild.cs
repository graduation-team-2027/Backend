namespace AISmokingDetection.Entities
{
    public class GalleryBuild
    {
        public int GalleryBuildId { get; set; }

        public long Version { get; set; }

        public string ModelVersion { get; set; } = string.Empty;


        public string EmbeddingModelName { get; set; } = string.Empty;

        public string EmbeddingModelVersion { get; set; } = string.Empty;

        public string PreprocessingVersion { get; set; } = string.Empty;
        public GalleryBuildStatus Status { get; set; } = GalleryBuildStatus.Queued;

        public DateTime StartedAtUtc { get; set; } = DateTime.UtcNow;

        public DateTime LastHeartbeatAtUtc { get; set; }

        public DateTime LeaseExpiresAtUtc { get; set; }

        public Guid LeaseToken { get; set; }

        public DateTime? CompletedAtUtc { get; set; }

        public string? ErrorMessage { get; set; }
    }
}
