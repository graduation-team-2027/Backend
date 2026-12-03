namespace AISmokingDetection.DTOs.Gallery
{
    public class GalleryStateResponseDto
    {
        public long DesiredVersion { get; set; }

        public long? AppliedVersion { get; set; }

        public DateTime LastUpdatedAtUtc { get; set; }

        public DateTime? LastBuildCompletedAtUtc { get; set; }
    }
}
