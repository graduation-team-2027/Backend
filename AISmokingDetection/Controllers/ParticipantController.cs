using AISmokingDetection.Data;
using AISmokingDetection.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AISmokingDetection.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class ParticipantController : ControllerBase
    {
        private const string ParticipantCodeIndex =
            "IX_Participants_ParticipantCode";

        private readonly AppDbContext _context;

        public ParticipantController(AppDbContext context)
        {
            _context = context;
        }

        [HttpGet]
        public async Task<IActionResult> GetActiveParticipants()
        {
            var participants = await _context.Participants
                .AsNoTracking()
                .Where(p => p.IsActive)
                .Select(p => new
                {
                    p.ParticipantId,
                    p.FullName,
                    p.ParticipantCode,
                    p.IsActive
                })
                .ToListAsync();

            return Ok(participants);
        }

        [Authorize(Roles = "Administrator")]
        [HttpPost]
        public async Task<IActionResult> EnrollParticipant(
            [FromBody] EnrollParticipantRequest request)
        {
            if (request == null ||
                string.IsNullOrWhiteSpace(request.FullName) ||
                string.IsNullOrWhiteSpace(request.ParticipantCode))
            {
                return BadRequest(new
                {
                    message = "FullName and ParticipantCode are required."
                });
            }

            var fullName = request.FullName.Trim();
            var participantCode = request.ParticipantCode.Trim();

            if (fullName.Length > 150 || participantCode.Length > 50)
            {
                return BadRequest(new
                {
                    message = "FullName must not exceed 150 characters and ParticipantCode must not exceed 50 characters."
                });
            }

            var codeExists = await _context.Participants
                .AnyAsync(p => p.ParticipantCode == participantCode);

            if (codeExists)
            {
                return Conflict(new
                {
                    message = "ParticipantCode already exists."
                });
            }

            var participant = new Participant
            {
                FullName = fullName,
                ParticipantCode = participantCode,
                IsActive = true
            };

            _context.Participants.Add(participant);

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (
                IsParticipantCodeUniqueViolation(ex))
            {
                return Conflict(new
                {
                    message = "ParticipantCode already exists."
                });
            }

            return StatusCode(
                StatusCodes.Status201Created,
                new
                {
                    participant.ParticipantId,
                    participant.FullName,
                    participant.ParticipantCode,
                    participant.IsActive
                });
        }

        private static bool IsParticipantCodeUniqueViolation(
            DbUpdateException exception)
        {
            var current = exception.InnerException;

            while (current != null)
            {
                if (current is SqlException sqlException &&
                    (sqlException.Number == 2601 ||
                     sqlException.Number == 2627) &&
                    sqlException.Message.Contains(
                        ParticipantCodeIndex,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                current = current.InnerException;
            }

            return false;
        }
    }

    public class EnrollParticipantRequest
    {
        public string FullName { get; set; } = string.Empty;

        public string ParticipantCode { get; set; } = string.Empty;
    }
}
