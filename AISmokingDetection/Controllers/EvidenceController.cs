using AISmokingDetection.Business.Interfaces;
using AISmokingDetection.DTOs.Evidence;
using AISmokingDetection.Filters;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AISmokingDetection.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class EvidenceController : ControllerBase
    {
        private readonly IEvidenceService _evidenceService;

        public EvidenceController(IEvidenceService evidenceService)
        {
            _evidenceService = evidenceService;
        }

        [AiServiceKey]
        [HttpPost]
        public async Task<IActionResult> CreateEvidence(CreateEvidenceDto dto)
        {
            try
            {
                var result = await _evidenceService.CreateEvidenceAsync(dto);

                return CreatedAtAction(
                    nameof(GetEvidenceById),
                    new { id = result.EvidenceId },
                    result);
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { message = ex.Message });
            }
        }

        [Authorize(Roles = "Administrator,Reviewer")]
        [HttpGet("incident/{incidentId:int}")]
        public async Task<IActionResult> GetEvidenceByIncidentId(int incidentId)
        {
            if (incidentId <= 0)
                return BadRequest(new { message = "Invalid incident ID." });

            try
            {
                var result = await _evidenceService.GetEvidenceByIncidentIdAsync(incidentId);
                return Ok(result);
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { message = ex.Message });
            }
        }

        [Authorize(Roles = "Administrator,Reviewer")]
        [HttpGet("{id:guid}")]
        public async Task<IActionResult> GetEvidenceById(Guid id)
        {
            if (id == Guid.Empty)
                return BadRequest(new { message = "Invalid evidence ID." });

            var result = await _evidenceService.GetEvidenceByIdAsync(id);

            if (result == null)
                return NotFound(new { message = "Evidence not found." });

            return Ok(result);
        }
    }
}
