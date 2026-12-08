using AISmokingDetection.Controllers;
using AISmokingDetection.Data;
using AISmokingDetection.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AISmokingDetection.Tests;

public class ParticipantControllerTests : IDisposable
{
    private readonly AppDbContext _context;
    private readonly ParticipantController _controller;

    public ParticipantControllerTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"ParticipantTests_{Guid.NewGuid()}")
            .Options;

        _context = new AppDbContext(options);
        _controller = new ParticipantController(_context);
    }

    [Fact]
    public async Task EnrollParticipant_MissingName_ReturnsBadRequest()
    {
        var result = await _controller.EnrollParticipant(
            new EnrollParticipantRequest
            {
                FullName = " ",
                ParticipantCode = "P-001"
            });

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task EnrollParticipant_MissingCode_ReturnsBadRequest()
    {
        var result = await _controller.EnrollParticipant(
            new EnrollParticipantRequest
            {
                FullName = "Test Participant",
                ParticipantCode = " "
            });

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task EnrollParticipant_NameTooLong_ReturnsBadRequest()
    {
        var result = await _controller.EnrollParticipant(
            new EnrollParticipantRequest
            {
                FullName = new string('A', 151),
                ParticipantCode = "P-001"
            });

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task EnrollParticipant_CodeTooLong_ReturnsBadRequest()
    {
        var result = await _controller.EnrollParticipant(
            new EnrollParticipantRequest
            {
                FullName = "Test Participant",
                ParticipantCode = new string('A', 51)
            });

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task EnrollParticipant_DuplicateCode_ReturnsConflict()
    {
        _context.Participants.Add(new Participant
        {
            FullName = "Existing Participant",
            ParticipantCode = "P-001",
            IsActive = true
        });

        await _context.SaveChangesAsync();

        var result = await _controller.EnrollParticipant(
            new EnrollParticipantRequest
            {
                FullName = "Another Participant",
                ParticipantCode = "P-001"
            });

        Assert.IsType<ConflictObjectResult>(result);
    }

    [Fact]
    public async Task EnrollParticipant_ValidRequest_CreatesParticipant()
    {
        var result = await _controller.EnrollParticipant(
            new EnrollParticipantRequest
            {
                FullName = "  Test Participant  ",
                ParticipantCode = "  P-002  "
            });

        var response = Assert.IsType<ObjectResult>(result);
        Assert.Equal(201, response.StatusCode);

        var participant = await _context.Participants
            .SingleAsync(p => p.ParticipantCode == "P-002");

        Assert.Equal("Test Participant", participant.FullName);
        Assert.True(participant.IsActive);
    }

    [Fact]
    public async Task GetActiveParticipants_ExcludesInactiveParticipants()
    {
        _context.Participants.AddRange(
            new Participant
            {
                FullName = "Active Participant",
                ParticipantCode = "P-001",
                IsActive = true
            },
            new Participant
            {
                FullName = "Inactive Participant",
                ParticipantCode = "P-002",
                IsActive = false
            });

        await _context.SaveChangesAsync();

        var result = await _controller.GetActiveParticipants();

        var response = Assert.IsType<OkObjectResult>(result);
        var participants = Assert.IsAssignableFrom<System.Collections.IEnumerable>(
            response.Value);

        Assert.Single(participants.Cast<object>());
    }

    public void Dispose()
    {
        _context.Database.EnsureDeleted();
        _context.Dispose();
    }
}
