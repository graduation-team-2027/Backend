using AISmokingDetection.Controllers;
using AISmokingDetection.Data;
using AISmokingDetection.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;

namespace AISmokingDetection.Tests;

public class StaffControllerTests : IDisposable
{
    private readonly AppDbContext _context;
    private readonly IConfiguration _configuration;
    private readonly StaffController _controller;
    private readonly PasswordHasher<Staff> _hasher = new();

    public StaffControllerTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"StaffTests_{Guid.NewGuid()}")
            .Options;

        _context = new AppDbContext(options);

        var key = Convert.ToBase64String(
            Encoding.UTF8.GetBytes("01234567890123456789012345678901"));

        _configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Key"] = key,
                ["Jwt:Issuer"] = "StaffTests",
                ["Jwt:Audience"] = "StaffTests"
            })
            .Build();

        _controller = new StaffController(_context, _configuration);
    }

    private Staff CreateStaff(
        string email = "staff@test.local",
        string password = "CorrectPassword123!",
        string role = "Reviewer",
        bool isActive = true)
    {
        var staff = new Staff
        {
            FullName = "Test Staff",
            Email = email,
            Role = role,
            IsActive = isActive
        };

        staff.PasswordHash = _hasher.HashPassword(staff, password);

        _context.Staff.Add(staff);
        _context.SaveChanges();

        return staff;
    }

    private void SetUser(int staffId)
    {
        var identity = new ClaimsIdentity(
            new[]
            {
                new Claim(ClaimTypes.NameIdentifier, staffId.ToString())
            },
            "Test");

        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(identity)
            }
        };
    }

    [Fact]
    public async Task Login_MissingEmail_ReturnsBadRequest()
    {
        var result = await _controller.Login(new LoginRequest
        {
            Email = " ",
            Password = "SomePassword123!"
        });

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task Login_MissingPassword_ReturnsBadRequest()
    {
        var result = await _controller.Login(new LoginRequest
        {
            Email = "staff@test.local",
            Password = " "
        });

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task Login_UnknownEmail_ReturnsUnauthorized()
    {
        var result = await _controller.Login(new LoginRequest
        {
            Email = "unknown@test.local",
            Password = "CorrectPassword123!"
        });

        Assert.IsType<UnauthorizedObjectResult>(result);
    }

    [Fact]
    public async Task Login_InactiveStaff_ReturnsUnauthorized()
    {
        CreateStaff(isActive: false);

        var result = await _controller.Login(new LoginRequest
        {
            Email = "staff@test.local",
            Password = "CorrectPassword123!"
        });

        Assert.IsType<UnauthorizedObjectResult>(result);
    }

    [Fact]
    public async Task Login_WrongPassword_ReturnsUnauthorized()
    {
        CreateStaff();

        var result = await _controller.Login(new LoginRequest
        {
            Email = "staff@test.local",
            Password = "WrongPassword123!"
        });

        Assert.IsType<UnauthorizedObjectResult>(result);
    }

    [Fact]
    public async Task Login_ValidCredentials_ReturnsValidJwt()
    {
        var staff = CreateStaff(role: "Administrator");

        var result = await _controller.Login(new LoginRequest
        {
            Email = "  staff@test.local  ",
            Password = "CorrectPassword123!"
        });

        var response = Assert.IsType<OkObjectResult>(result);
        Assert.NotNull(response.Value);

        var tokenValue = response.Value.GetType()
            .GetProperty("accessToken")!
            .GetValue(response.Value) as string;

        Assert.False(string.IsNullOrWhiteSpace(tokenValue));

        var token = new JwtSecurityTokenHandler()
            .ReadJwtToken(tokenValue);

        Assert.Equal(staff.StaffId.ToString(),
            token.Claims.First(c => c.Type == ClaimTypes.NameIdentifier).Value);

        Assert.Equal("Administrator",
            token.Claims.First(c => c.Type == ClaimTypes.Role).Value);

        Assert.Equal("staff@test.local",
            token.Claims.First(c => c.Type == ClaimTypes.Email).Value);

        Assert.Equal("StaffTests", token.Issuer);
        Assert.Contains("StaffTests", token.Audiences);
        Assert.True(token.ValidTo > DateTime.UtcNow);
    }

    [Fact]
    public async Task Login_MissingJwtConfiguration_ReturnsServerError()
    {
        CreateStaff();

        var emptyConfiguration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>())
            .Build();

        var controller = new StaffController(_context, emptyConfiguration);

        var result = await controller.Login(new LoginRequest
        {
            Email = "staff@test.local",
            Password = "CorrectPassword123!"
        });

        var response = Assert.IsType<ObjectResult>(result);
        Assert.Equal(500, response.StatusCode);
    }

    [Fact]
    public async Task CreateStaff_MissingRequiredFields_ReturnsBadRequest()
    {
        var result = await _controller.CreateStaff(new CreateStaffRequest
        {
            FullName = " ",
            Email = "new@test.local",
            Password = "ValidPassword123!",
            Role = "Reviewer"
        });

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task CreateStaff_ShortPassword_ReturnsBadRequest()
    {
        var result = await _controller.CreateStaff(new CreateStaffRequest
        {
            FullName = "New Staff",
            Email = "new@test.local",
            Password = "Short123!",
            Role = "Reviewer"
        });

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task CreateStaff_DuplicateEmail_ReturnsConflict()
    {
        CreateStaff();

        var result = await _controller.CreateStaff(new CreateStaffRequest
        {
            FullName = "Another Staff",
            Email = "staff@test.local",
            Password = "ValidPassword123!",
            Role = "Reviewer"
        });

        Assert.IsType<ConflictObjectResult>(result);
    }

    [Fact]
    public async Task CreateStaff_InvalidRole_ReturnsBadRequest()
    {
        var result = await _controller.CreateStaff(new CreateStaffRequest
        {
            FullName = "New Staff",
            Email = "new@test.local",
            Password = "ValidPassword123!",
            Role = "SuperAdmin"
        });

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Theory]
    [InlineData("Administrator")]
    [InlineData("Reviewer")]
    public async Task CreateStaff_ValidRequest_CreatesHashedPassword(string role)
    {
        var result = await _controller.CreateStaff(new CreateStaffRequest
        {
            FullName = "  New Staff  ",
            Email = "  new@test.local  ",
            Password = "ValidPassword123!",
            Role = role
        });

        Assert.IsType<CreatedAtActionResult>(result);

        var staff = await _context.Staff
            .SingleAsync(s => s.Email == "new@test.local");

        Assert.Equal("New Staff", staff.FullName);
        Assert.Equal(role, staff.Role);
        Assert.True(staff.IsActive);
        Assert.NotEqual("ValidPassword123!", staff.PasswordHash);

        Assert.Equal(
            PasswordVerificationResult.Success,
            _hasher.VerifyHashedPassword(
                staff,
                staff.PasswordHash,
                "ValidPassword123!"));
    }

    [Fact]
    public async Task GetCurrentStaff_ActiveStaff_ReturnsStaffWithoutPasswordHash()
    {
        var staff = CreateStaff();
        SetUser(staff.StaffId);

        var result = await _controller.GetCurrentStaff();

        var response = Assert.IsType<OkObjectResult>(result);
        Assert.NotNull(response.Value);

        Assert.Null(response.Value.GetType().GetProperty("PasswordHash"));
    }

    [Fact]
    public async Task GetCurrentStaff_InactiveStaff_ReturnsUnauthorized()
    {
        var staff = CreateStaff(isActive: false);
        SetUser(staff.StaffId);

        var result = await _controller.GetCurrentStaff();

        Assert.IsType<UnauthorizedResult>(result);
    }

    [Fact]
    public async Task GetCurrentStaff_InvalidStaffIdClaim_ReturnsUnauthorized()
    {
        var identity = new ClaimsIdentity(
            new[] { new Claim(ClaimTypes.NameIdentifier, "invalid") },
            "Test");

        _controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(identity)
            }
        };

        var result = await _controller.GetCurrentStaff();

        Assert.IsType<UnauthorizedResult>(result);
    }

    [Fact]
    public async Task GetAllStaff_DoesNotExposePasswordHashes()
    {
        CreateStaff();
        CreateStaff(
            email: "second@test.local",
            role: "Administrator");

        var result = await _controller.GetAllStaff();

        var response = Assert.IsType<OkObjectResult>(result);
        var staffList = Assert.IsAssignableFrom<System.Collections.IEnumerable>(
            response.Value);

        foreach (var item in staffList)
        {
            Assert.NotNull(item);
            Assert.Null(item.GetType().GetProperty("PasswordHash"));
        }
    }

    public void Dispose()
    {
        _context.Database.EnsureDeleted();
        _context.Dispose();
    }
}
