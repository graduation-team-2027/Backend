using AISmokingDetection.Business.Interfaces;
using AISmokingDetection.DTOs.Incident;
using AISmokingDetection.Filters;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AISmokingDetection.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class IncidentController : ControllerBase
    {
        private readonly IIncidentService _incidentService;

        public IncidentController(IIncidentService incidentService)
        {
            _incidentService = incidentService;
        }

        [HttpPost]
        [AiServiceKey]
        public async Task<IActionResult> CreateIncident(CreateIncidentDto dto)
        {
            try
            {
                var result = await _incidentService.CreateIncidentAsync(dto);

                return CreatedAtAction(
                    nameof(GetIncidentById),
                    new { id = result.IncidentId },
                    result);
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
        [HttpGet]
        public async Task<IActionResult> GetAllIncidents()
        {
            var result = await _incidentService.GetAllIncidentsAsync();
            return Ok(result);
        }

        [Authorize(Roles = "Administrator,Reviewer")]
        [HttpGet("{id:int}")]
        public async Task<IActionResult> GetIncidentById(int id)
        {
            if (id <= 0)
                return BadRequest(new { message = "Invalid incident ID." });

            var result = await _incidentService.GetIncidentByIdAsync(id);

            if (result == null)
                return NotFound(new { message = "Incident not found." });

            return Ok(result);
        }
    }
}
