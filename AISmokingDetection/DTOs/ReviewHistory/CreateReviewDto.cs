namespace AISmokingDetection.DTOs.ReviewHistory
{
    public class CreateReviewDto
    {
        public string Decision { get; set; } = string.Empty;
        public string? ReviewReason { get; set; }
    }
}
