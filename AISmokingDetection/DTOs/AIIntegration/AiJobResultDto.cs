using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace AISmokingDetection.DTOs.AIIntegration
{
    public sealed class AiJobResultDto
    {
        [JsonPropertyName("schema_version")]
        [Required]
        public required string SchemaVersion { get; init; }

        [JsonPropertyName("job_id")]
        [Range(1, int.MaxValue)]
        public int JobId { get; init; }

        [JsonPropertyName("attempt_id")]
        [Required]
        public required string AttemptId { get; init; }

        [JsonPropertyName("data_origin")]
        [Required]
        public required string DataOrigin { get; init; }

        [JsonPropertyName("model_version")]
        [Required]
        public required string ModelVersion { get; init; }

        [JsonPropertyName("gallery_version")]
        [Required]
        public required string GalleryVersion { get; init; }

        [JsonPropertyName("config_version")]
        [Required]
        public required string ConfigVersion { get; init; }

        [JsonPropertyName("events")]
        [Required]
        public required List<AiEventResultDto> Events { get; init; }
    }

    public sealed class AiEventResultDto
    {
        [JsonPropertyName("event_id")]
        public Guid EventId { get; init; }

        [JsonPropertyName("track_id")]
        [Required]
        public required string TrackId { get; init; }

        [JsonPropertyName("event_type")]
        [Required]
        public required string EventType { get; init; }

        [JsonPropertyName("start_seconds")]
        [Range(0, double.MaxValue)]
        public decimal StartSeconds { get; init; }

        [JsonPropertyName("end_seconds")]
        [Range(0, double.MaxValue)]
        public decimal EndSeconds { get; init; }

        [JsonPropertyName("event_score")]
        public decimal EventScore { get; init; }

        [JsonPropertyName("identity_status")]
        [Required]
        public required string IdentityStatus { get; init; }

        [JsonPropertyName("participant_id")]
        public int? ParticipantId { get; init; }

        [JsonPropertyName("evidence_id")]
        public Guid EvidenceId { get; init; }
    }
}
