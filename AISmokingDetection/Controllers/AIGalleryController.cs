using AISmokingDetection.Filters;
using AISmokingDetection.Data;
using AISmokingDetection.Entities;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;
using AISmokingDetection.Business.Exceptions;
using AISmokingDetection.Business.Interfaces;
using AISmokingDetection.DTOs.Gallery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AISmokingDetection.Controllers
{
    [ApiController]
    [Route("api/ai/gallery")]
    [AllowAnonymous]
    [SwaggerSecurityScheme("AiServiceKey")]
    public class AIGalleryController : ControllerBase
    {
        private readonly IGalleryVersionService _galleryService;
        private readonly IConfiguration _configuration;
        private readonly AppDbContext _context;

        public AIGalleryController(
            IGalleryVersionService galleryService,
            IConfiguration configuration,
            AppDbContext context)
        {
            _galleryService = galleryService;
            _configuration = configuration;
            _context = context;
        }

        [HttpGet("manifest")]
        public async Task<IActionResult> GetManifest(
            CancellationToken cancellationToken)
        {
            var authorizationResult = ValidateAiServiceKey();

            if (authorizationResult != null)
                return authorizationResult;

            var references = await _context.FaceReferenceMetadata
                .AsNoTracking()
                .Where(r =>
                    r.IsActive &&
                    r.Status == EnrollmentStatus.Ready &&
                    r.Participant.IsActive)
                .OrderBy(r => r.FaceReferenceMetadataId)
                .Select(r => new
                {
                    r.FaceReferenceMetadataId,
                    r.ParticipantId
                })
                .ToListAsync(cancellationToken);

            return Ok(new
            {
                count = references.Count,
                references
            });
        }
        [HttpGet("state")]
        public async Task<IActionResult> GetState(
            CancellationToken cancellationToken)
        {
            var authorizationResult = ValidateAiServiceKey();

            if (authorizationResult != null)
                return authorizationResult;

            try
            {
                var state = await _galleryService.GetStateAsync(cancellationToken);
                return Ok(state);
            }
            catch (InvalidOperationException ex)
            {
                return StatusCode(
                    StatusCodes.Status503ServiceUnavailable,
                    new { message = ex.Message });
            }
        }

        [HttpPost("builds")]
        public async Task<IActionResult> StartBuild(
            [FromBody] StartGalleryBuildRequestDto request,
            CancellationToken cancellationToken)
        {
            var authorizationResult = ValidateAiServiceKey();

            if (authorizationResult != null)
                return authorizationResult;

            if (request == null ||
                string.IsNullOrWhiteSpace(request.ModelVersion))
            {
                return BadRequest(new { message = "Model version is required." });
            }

            if (request.ModelVersion.Trim().Length > 200)
            {
                return BadRequest(new
                {
                    message = "Model version cannot exceed 200 characters."
                });
            }

            if (string.IsNullOrWhiteSpace(request.EmbeddingModelName) ||
                string.IsNullOrWhiteSpace(request.EmbeddingModelVersion) ||
                string.IsNullOrWhiteSpace(request.PreprocessingVersion))
            {
                return BadRequest(new
                {
                    message = "Embedding model name, embedding model version, and preprocessing version are required."
                });
            }

            if (request.EmbeddingModelName.Trim().Length > 200 ||
                request.EmbeddingModelVersion.Trim().Length > 200 ||
                request.PreprocessingVersion.Trim().Length > 200)
            {
                return BadRequest(new
                {
                    message = "Embedding metadata values cannot exceed 200 characters."
                });
            }

            try
            {
                var build = await _galleryService.StartBuildAsync(
                    request.ModelVersion,
                    request.EmbeddingModelName,
                    request.EmbeddingModelVersion,
                    request.PreprocessingVersion,
                    cancellationToken);

                return StatusCode(StatusCodes.Status201Created, build);
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (GalleryStateUnavailableException ex)
            {
                return StatusCode(
                    StatusCodes.Status503ServiceUnavailable,
                    new { message = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return Conflict(new { message = ex.Message });
            }
        }

        [HttpPost("builds/{id:int}/heartbeat")]
        public async Task<IActionResult> Heartbeat(
            int id,
            [FromBody] HeartbeatGalleryBuildRequestDto request,
            CancellationToken cancellationToken)
        {
            var authorizationResult = ValidateAiServiceKey();

            if (authorizationResult != null)
                return authorizationResult;

            if (id <= 0 || request == null ||
                request.LeaseToken == Guid.Empty)
            {
                return BadRequest(new
                {
                    message = "A valid build ID and lease token are required."
                });
            }

            try
            {
                var build = await _galleryService.HeartbeatAsync(
                    id,
                    request.LeaseToken,
                    cancellationToken);

                return Ok(build);
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (GalleryStateUnavailableException ex)
            {
                return StatusCode(
                    StatusCodes.Status503ServiceUnavailable,
                    new { message = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return Conflict(new { message = ex.Message });
            }
        }

        [HttpPost("builds/{id:int}/complete")]
        public async Task<IActionResult> CompleteBuild(
            int id,
            [FromBody] CompleteGalleryBuildRequestDto request,
            CancellationToken cancellationToken)
        {
            var authorizationResult = ValidateAiServiceKey();

            if (authorizationResult != null)
                return authorizationResult;

            if (id <= 0 || request == null ||
                request.LeaseToken == Guid.Empty)
            {
                return BadRequest(new
                {
                    message = "A valid gallery build ID and lease token are required."
                });
            }

            if (request.Success &&
                !string.IsNullOrWhiteSpace(request.ErrorMessage))
            {
                return BadRequest(new
                {
                    message = "Error message must be omitted when the build succeeds."
                });
            }

            if (!request.Success &&
                string.IsNullOrWhiteSpace(request.ErrorMessage))
            {
                return BadRequest(new
                {
                    message = "Error message is required when the build fails."
                });
            }

            if (request.ErrorMessage?.Trim().Length > 2000)
            {
                return BadRequest(new
                {
                    message = "Error message cannot exceed 2000 characters."
                });
            }

            try
            {
                var build = await _galleryService.CompleteBuildAsync(
                    id,
                    request.LeaseToken,
                    request.Success,
                    request.ErrorMessage,
                    cancellationToken);

                return Ok(build);
            }
            catch (KeyNotFoundException)
            {
                return NotFound(new { message = "Gallery build was not found." });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (GalleryStateUnavailableException ex)
            {
                return StatusCode(
                    StatusCodes.Status503ServiceUnavailable,
                    new { message = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return Conflict(new { message = ex.Message });
            }
        }

        private IActionResult? ValidateAiServiceKey()
        {
            var configuredKey = _configuration["AI:ServiceKey"];

            if (string.IsNullOrWhiteSpace(configuredKey))
            {
                return StatusCode(
                    StatusCodes.Status503ServiceUnavailable,
                    new
                    {
                        message = "AI service authentication is not configured."
                    });
            }

            var providedKey = Request.Headers["X-AI-Service-Key"].ToString();

            if (string.IsNullOrWhiteSpace(providedKey))
                return Unauthorized();

            var expectedBytes = Encoding.UTF8.GetBytes(configuredKey);
            var providedBytes = Encoding.UTF8.GetBytes(providedKey);

            if (expectedBytes.Length != providedBytes.Length ||
                !CryptographicOperations.FixedTimeEquals(
                    expectedBytes,
                    providedBytes))
            {
                return Unauthorized();
            }

            return null;
        }
    }
}
