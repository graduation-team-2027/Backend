namespace AISmokingDetection.DTOs.Gallery
{
    public class CompleteGalleryBuildRequestDto
    {
        public Guid LeaseToken { get; set; }

        public bool Success { get; set; }

        public string? ErrorMessage { get; set; }
    }
}
