using AISmokingDetection.Business.Interfaces;
using AISmokingDetection.DTOs.ProcessingJob;
using AISmokingDetection.Filters;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AISmokingDetection.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class ProcessingJobController : ControllerBase
    {
        private readonly IProcessingJobService _processingJobService;

        public ProcessingJobController(IProcessingJobService processingJobService)
        {
            _processingJobService = processingJobService;
        }

        [HttpPost]
        [AiServiceKey]
        public async Task<IActionResult> CreateJob(CreateProcessingJobDto dto)
        {
            try
            {
                var result = await _processingJobService.CreateJobAsync(dto);

                return CreatedAtAction(
                    nameof(GetJobById),
                    new { id = result.ProcessingJobId },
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
        [HttpGet("{id:int}")]
        public async Task<IActionResult> GetJobById(int id)
        {
            if (id <= 0)
                return BadRequest(new { message = "Invalid processing job ID." });

            var result = await _processingJobService.GetJobByIdAsync(id);

            if (result == null)
                return NotFound(new { message = "Processing job not found." });

            return Ok(result);
        }

        [HttpPatch("{id:int}/start")]
        [AiServiceKey]
        public async Task<IActionResult> StartJob(int id)
        {
            if (id <= 0)
                return BadRequest(new { message = "Invalid processing job ID." });

            try
            {
                await _processingJobService.MarkAsProcessingAsync(id);
                return Ok(new { message = "Job started successfully." });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { message = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return Conflict(new { message = ex.Message });
            }
        }

        [HttpPatch("{id:int}/complete")]
        [AiServiceKey]
        public async Task<IActionResult> CompleteJob(int id)
        {
            if (id <= 0)
                return BadRequest(new { message = "Invalid processing job ID." });

            try
            {
                await _processingJobService.CompleteJobAsync(id);
                return Ok(new { message = "Job completed successfully." });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { message = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return Conflict(new { message = ex.Message });
            }
        }

        [HttpPatch("{id:int}/fail")]
        [AiServiceKey]
        public async Task<IActionResult> FailJob(int id, [FromBody] string errorCode)
        {
            if (id <= 0)
                return BadRequest(new { message = "Invalid processing job ID." });

            try
            {
                await _processingJobService.FailJobAsync(id, errorCode);
                return Ok(new { message = "Job failed." });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { message = ex.Message });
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
    }
}
