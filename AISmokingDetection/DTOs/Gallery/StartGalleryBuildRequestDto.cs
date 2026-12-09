namespace AISmokingDetection.DTOs.Gallery
{
    public class StartGalleryBuildRequestDto
    {
        public string ModelVersion { get; set; } = string.Empty;
        public string EmbeddingModelName { get; set; } = string.Empty;
        public string EmbeddingModelVersion { get; set; } = string.Empty;
        public string PreprocessingVersion { get; set; } = string.Empty;
    }
}
