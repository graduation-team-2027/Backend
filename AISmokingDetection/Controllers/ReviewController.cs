using AISmokingDetection.Business.Interfaces;
using AISmokingDetection.DTOs.ReviewHistory;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Collections.Generic;
using System.Security.Claims;

namespace AISmokingDetection.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class ReviewController : ControllerBase
    {
        private readonly IReviewService _reviewService;

        public ReviewController(IReviewService reviewService)
        {
            _reviewService = reviewService;
        }

        [Authorize(Roles = "Administrator,Reviewer")]
        [HttpPost("incident/{incidentId:int}")]
        public async Task<IActionResult> CreateReview(
            int incidentId,
            CreateReviewDto dto)
        {
            if (incidentId <= 0)
                return BadRequest(new { message = "Invalid incident ID." });

            var staffIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

            if (!int.TryParse(staffIdClaim, out var reviewerId) || reviewerId <= 0)
                return Unauthorized();

            try
            {
                var result = await _reviewService.CreateReviewAsync(
                    incidentId, reviewerId, dto);

                return CreatedAtAction(
                    nameof(GetReviewsByIncidentId),
                    new { incidentId },
                    result);
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { message = ex.Message });
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(
                    StatusCodes.Status403Forbidden,
                    new { message = ex.Message });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return Conflict(new { message = ex.Message });
            }
        }

        [Authorize(Roles = "Administrator,Reviewer")]
        [HttpGet("incident/{incidentId:int}")]
        public async Task<IActionResult> GetReviewsByIncidentId(int incidentId)
        {
            if (incidentId <= 0)
                return BadRequest(new { message = "Invalid incident ID." });

            try
            {
                var result = await _reviewService.GetReviewsByIncidentIdAsync(incidentId);
                return Ok(result);
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { message = ex.Message });
            }
        }
    }
}
