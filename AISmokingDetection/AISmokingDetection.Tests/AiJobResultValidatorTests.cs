using AISmokingDetection.DTOs.AIIntegration;

namespace AISmokingDetection.Tests;

public class AiJobResultValidatorTests
{
    private static AiJobResultDto ValidResult(
        List<AiEventResultDto>? events = null)
    {
        return new AiJobResultDto
        {
            SchemaVersion = "1.0",
            JobId = 123,
            AttemptId = "attempt-1",
            DataOrigin = "model_output",
            ModelVersion = "smoking-model-v1",
            GalleryVersion = "gallery-v1",
            ConfigVersion = "config-v1",
            Events = events ?? new List<AiEventResultDto> { ValidEvent() }
        };
    }

    private static AiEventResultDto ValidEvent(
        string identityStatus = "matched_candidate",
        int? participantId = 15)
    {
        return new AiEventResultDto
        {
            EventId = Guid.NewGuid(),
            TrackId = "track-1",
            EventType = "smoking",
            StartSeconds = 12.5m,
            EndSeconds = 18.2m,
            EventScore = 0.91m,
            IdentityStatus = identityStatus,
            ParticipantId = participantId,
            EvidenceId = Guid.NewGuid()
        };
    }

    [Fact]
    public void Validate_ValidMatchedCandidate_ReturnsNoErrors()
    {
        var errors = AiJobResultValidator.Validate(ValidResult());

        Assert.Empty(errors);
    }

    [Fact]
    public void Validate_EmptyEvents_IsAccepted()
    {
        var result = ValidResult(new List<AiEventResultDto>());

        var errors = AiJobResultValidator.Validate(result);

        Assert.Empty(errors);
    }

    [Fact]
    public void Validate_NullResult_ReturnsError()
    {
        var errors = AiJobResultValidator.Validate(null);

        Assert.Contains("Result cannot be null.", errors);
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("insufficient_quality")]
    public void Validate_NonMatchedIdentityWithNullParticipant_IsAccepted(
        string identityStatus)
    {
        var result = ValidResult(new List<AiEventResultDto>
        {
            ValidEvent(identityStatus, null)
        });

        var errors = AiJobResultValidator.Validate(result);

        Assert.Empty(errors);
    }

    [Fact]
    public void Validate_MatchedCandidateWithoutParticipant_IsRejected()
    {
        var result = ValidResult(new List<AiEventResultDto>
        {
            ValidEvent("matched_candidate", null)
        });

        var errors = AiJobResultValidator.Validate(result);

        Assert.Contains(
            errors,
            error => error.Contains("ParticipantId must be positive"));
    }

    [Fact]
    public void Validate_UnknownWithParticipant_IsRejected()
    {
        var result = ValidResult(new List<AiEventResultDto>
        {
            ValidEvent("unknown", 15)
        });

        var errors = AiJobResultValidator.Validate(result);

        Assert.Contains(
            errors,
            error => error.Contains("ParticipantId must be null"));
    }

    [Fact]
    public void Validate_UnsupportedIdentityStatus_IsRejected()
    {
        var result = ValidResult(new List<AiEventResultDto>
        {
            ValidEvent("unrecognized", null)
        });

        var errors = AiJobResultValidator.Validate(result);

        Assert.Contains(
            errors,
            error => error.Contains("IdentityStatus is not supported"));
    }

    [Fact]
    public void Validate_EndBeforeStart_IsRejected()
    {
        var item = ValidEvent();
        item = new AiEventResultDto
        {
            EventId = item.EventId,
            TrackId = item.TrackId,
            EventType = item.EventType,
            StartSeconds = 20,
            EndSeconds = 10,
            EventScore = item.EventScore,
            IdentityStatus = item.IdentityStatus,
            ParticipantId = item.ParticipantId,
            EvidenceId = item.EvidenceId
        };

        var errors = AiJobResultValidator.Validate(
            ValidResult(new List<AiEventResultDto> { item }));

        Assert.Contains(
            errors,
            error => error.Contains("EndSeconds must be greater than StartSeconds"));
    }

    [Fact]
    public void Validate_NegativeStartTime_IsRejected()
    {
        var item = ValidEvent();
        item = new AiEventResultDto
        {
            EventId = item.EventId,
            TrackId = item.TrackId,
            EventType = item.EventType,
            StartSeconds = -1,
            EndSeconds = 10,
            EventScore = item.EventScore,
            IdentityStatus = item.IdentityStatus,
            ParticipantId = item.ParticipantId,
            EvidenceId = item.EvidenceId
        };

        var errors = AiJobResultValidator.Validate(
            ValidResult(new List<AiEventResultDto> { item }));

        Assert.Contains(
            errors,
            error => error.Contains("StartSeconds cannot be negative"));
    }

    [Fact]
    public void Validate_EmptyEventId_IsRejected()
    {
        var item = ValidEvent();
        item = new AiEventResultDto
        {
            EventId = Guid.Empty,
            TrackId = item.TrackId,
            EventType = item.EventType,
            StartSeconds = item.StartSeconds,
            EndSeconds = item.EndSeconds,
            EventScore = item.EventScore,
            IdentityStatus = item.IdentityStatus,
            ParticipantId = item.ParticipantId,
            EvidenceId = item.EvidenceId
        };

        var errors = AiJobResultValidator.Validate(
            ValidResult(new List<AiEventResultDto> { item }));

        Assert.Contains(
            errors,
            error => error.Contains("EventId must not be empty"));
    }

    [Fact]
    public void Validate_EmptyEvidenceId_IsRejected()
    {
        var item = ValidEvent();
        item = new AiEventResultDto
        {
            EventId = item.EventId,
            TrackId = item.TrackId,
            EventType = item.EventType,
            StartSeconds = item.StartSeconds,
            EndSeconds = item.EndSeconds,
            EventScore = item.EventScore,
            IdentityStatus = item.IdentityStatus,
            ParticipantId = item.ParticipantId,
            EvidenceId = Guid.Empty
        };

        var errors = AiJobResultValidator.Validate(
            ValidResult(new List<AiEventResultDto> { item }));

        Assert.Contains(
            errors,
            error => error.Contains("EvidenceId must not be empty"));
    }

    [Fact]
    public void Validate_ZeroJobId_IsRejected()
    {
        var result = new AiJobResultDto
        {
            SchemaVersion = "1.0",
            JobId = 0,
            AttemptId = "attempt-1",
            DataOrigin = "model_output",
            ModelVersion = "model-v1",
            GalleryVersion = "gallery-v1",
            ConfigVersion = "config-v1",
            Events = new List<AiEventResultDto>()
        };

        var errors = AiJobResultValidator.Validate(result);

        Assert.Contains("JobId must be greater than zero.", errors);
    }
}
