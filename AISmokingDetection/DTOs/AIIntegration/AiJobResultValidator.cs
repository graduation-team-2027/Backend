using AISmokingDetection.DTOs.AIIntegration;

namespace AISmokingDetection.DTOs.AIIntegration
{
    public static class AiJobResultValidator
    {
        private static readonly HashSet<string> AllowedIdentityStatuses =
            new(StringComparer.OrdinalIgnoreCase)
            {
                "matched_candidate",
                "unknown",
                "insufficient_quality"
            };

        public static IReadOnlyList<string> Validate(AiJobResultDto? result)
        {
            var errors = new List<string>();

            if (result is null)
            {
                errors.Add("Result cannot be null.");
                return errors;
            }

            if (string.IsNullOrWhiteSpace(result.SchemaVersion))
                errors.Add("SchemaVersion is required.");

            if (result.JobId <= 0)
                errors.Add("JobId must be greater than zero.");

            if (string.IsNullOrWhiteSpace(result.AttemptId))
                errors.Add("AttemptId is required.");

            if (string.IsNullOrWhiteSpace(result.DataOrigin))
                errors.Add("DataOrigin is required.");

            if (string.IsNullOrWhiteSpace(result.ModelVersion))
                errors.Add("ModelVersion is required.");

            if (string.IsNullOrWhiteSpace(result.GalleryVersion))
                errors.Add("GalleryVersion is required.");

            if (string.IsNullOrWhiteSpace(result.ConfigVersion))
                errors.Add("ConfigVersion is required.");

            if (result.Events is null)
            {
                errors.Add("Events cannot be null.");
                return errors;
            }

            for (var i = 0; i < result.Events.Count; i++)
            {
                var item = result.Events[i];
                var prefix = $"Events[{i}]";

                if (item is null)
                {
                    errors.Add($"{prefix} cannot be null.");
                    continue;
                }

                if (item.EventId == Guid.Empty)
                    errors.Add($"{prefix}.EventId must not be empty.");

                if (string.IsNullOrWhiteSpace(item.TrackId))
                    errors.Add($"{prefix}.TrackId is required.");

                if (string.IsNullOrWhiteSpace(item.EventType))
                    errors.Add($"{prefix}.EventType is required.");

                if (item.StartSeconds < 0)
                    errors.Add($"{prefix}.StartSeconds cannot be negative.");

                if (item.EndSeconds <= item.StartSeconds)
                    errors.Add($"{prefix}.EndSeconds must be greater than StartSeconds.");

                if (item.EvidenceId == Guid.Empty)
                    errors.Add($"{prefix}.EvidenceId must not be empty.");

                ValidateIdentity(item, prefix, errors);
            }

            return errors;
        }

        private static void ValidateIdentity(
            AiEventResultDto item,
            string prefix,
            List<string> errors)
        {
            if (string.IsNullOrWhiteSpace(item.IdentityStatus))
            {
                errors.Add($"{prefix}.IdentityStatus is required.");
                return;
            }

            if (!AllowedIdentityStatuses.Contains(item.IdentityStatus))
            {
                errors.Add($"{prefix}.IdentityStatus is not supported.");
                return;
            }

            if (string.Equals(
                item.IdentityStatus,
                "matched_candidate",
                StringComparison.OrdinalIgnoreCase))
            {
                if (item.ParticipantId is null or <= 0)
                    errors.Add($"{prefix}.ParticipantId must be positive for matched_candidate.");
            }
            else if (item.ParticipantId is not null)
            {
                errors.Add($"{prefix}.ParticipantId must be null for unknown or insufficient_quality.");
            }
        }
    }
}
