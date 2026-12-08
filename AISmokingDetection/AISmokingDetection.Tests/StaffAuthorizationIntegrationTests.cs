using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using AISmokingDetection.Controllers;
using AISmokingDetection.Data;
using AISmokingDetection.Entities;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;

namespace AISmokingDetection.Tests;

public class StaffAuthorizationIntegrationTests : IDisposable
{
    private const string Issuer = "StaffAuthorizationTests";
    private const string Audience = "StaffAuthorizationTests";

    private readonly byte[] _keyBytes =
        Encoding.UTF8.GetBytes("01234567890123456789012345678901");

    private readonly TestServer _server;
    private readonly HttpClient _client;

    private readonly int _adminId;
    private readonly int _reviewerId;

    public StaffAuthorizationIntegrationTests()
    {
        var key = new SymmetricSecurityKey(_keyBytes);

        var databaseName = $"Authorization_{Guid.NewGuid()}";
        var builder = new WebHostBuilder()
            .ConfigureServices(services =>
            {
                services.AddDbContext<AppDbContext>(options =>
                    options.UseInMemoryDatabase(databaseName));

                services.AddControllers()
                    .AddApplicationPart(typeof(StaffController).Assembly);

                services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                    .AddJwtBearer(options =>
                    {
                        options.IncludeErrorDetails = true;
                        options.TokenValidationParameters = new TokenValidationParameters
                        {
                            ValidateIssuer = true,
                            ValidIssuer = Issuer,
                            ValidateAudience = true,
                            ValidAudience = Audience,
                            ValidateIssuerSigningKey = true,
                            IssuerSigningKey = key,
                            ValidateLifetime = true,
                            ClockSkew = TimeSpan.FromMinutes(1),
                            NameClaimType = ClaimTypes.Name,
                            RoleClaimType = ClaimTypes.Role
                        };

                    });

                services.AddAuthorization();
            })
            .Configure(app =>
            {
                app.UseRouting();
                app.UseAuthentication();
                app.UseAuthorization();

                app.UseEndpoints(endpoints =>
                {
                    endpoints.MapControllers();
                });
            });

        _server = new TestServer(builder);
        _client = _server.CreateClient();

        using var scope = _server.Services.CreateScope();

        var context = scope.ServiceProvider
            .GetRequiredService<AppDbContext>();

        context.Database.EnsureCreated();

        var hasher = new Microsoft.AspNetCore.Identity.PasswordHasher<Staff>();

        var admin = new Staff
        {
            FullName = "Test Administrator",
            Email = "admin@test.local",
            Role = "Administrator",
            IsActive = true
        };

        admin.PasswordHash = hasher.HashPassword(admin, "AdminPassword123!");

        var reviewer = new Staff
        {
            FullName = "Test Reviewer",
            Email = "reviewer@test.local",
            Role = "Reviewer",
            IsActive = true
        };

        reviewer.PasswordHash = hasher.HashPassword(reviewer, "ReviewerPassword123!");

        context.Staff.AddRange(admin, reviewer);
        context.SaveChanges();

        _adminId = admin.StaffId;
        _reviewerId = reviewer.StaffId;
    }

    private string CreateToken(
        int staffId,
        string role,
        DateTime? expires = null,
        byte[]? signingKey = null)
    {
        var expiration = expires ?? DateTime.UtcNow.AddMinutes(30);
        var notBefore = expiration < DateTime.UtcNow
            ? expiration.AddMinutes(-5)
            : DateTime.UtcNow.AddMinutes(-2);

        var key = new SymmetricSecurityKey(signingKey ?? _keyBytes);

        var credentials = new SigningCredentials(
            key,
            SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: Issuer,
            audience: Audience,
            claims: new[]
            {
                new Claim(ClaimTypes.NameIdentifier, staffId.ToString()),
                new Claim(ClaimTypes.Name, $"Test {role}"),
                new Claim(ClaimTypes.Email, $"{role.ToLowerInvariant()}@test.local"),
                new Claim(ClaimTypes.Role, role)
            },
            notBefore: notBefore,
            expires: expiration,
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private void AuthenticateAs(int staffId, string role)
    {
        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue(
                "Bearer",
                CreateToken(staffId, role));
    }

    [Fact]
    public async Task GetAllStaff_WithoutToken_Returns401()
    {
        var response = await _client.GetAsync("/api/Staff");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetAllStaff_WithReviewerToken_Returns403()
    {
AuthenticateAs(_reviewerId, "Reviewer");

        var response = await _client.GetAsync("/api/Staff");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task CreateStaff_WithReviewerToken_Returns403()
    {
AuthenticateAs(_reviewerId, "Reviewer");

        var response = await _client.PostAsJsonAsync(
            "/api/Staff",
            new
            {
                FullName = "Unauthorized Staff",
                Email = "unauthorized@test.local",
                Password = "ValidPassword123!",
                Role = "Reviewer"
            });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetAllStaff_WithAdministratorToken_Returns200()
    {
        AuthenticateAs(_adminId, "Administrator");

        var response = await _client.GetAsync("/api/Staff");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task GetCurrentStaff_WithReviewerToken_Returns200()
    {
AuthenticateAs(_reviewerId, "Reviewer");

        var response = await _client.GetAsync("/api/Staff/me");
Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task GetCurrentStaff_WithoutToken_Returns401()
    {
        var response = await _client.GetAsync("/api/Staff/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetAllStaff_WithExpiredToken_Returns401()
    {
        var expiredToken = CreateToken(
            _adminId,
            "Administrator",
            DateTime.UtcNow.AddMinutes(-10));

        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", expiredToken);

        var response = await _client.GetAsync("/api/Staff");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetAllStaff_WithInvalidSignature_Returns401()
    {
        var wrongKey = Encoding.UTF8.GetBytes(
            "98765432109876543210987654321098");

        var invalidToken = CreateToken(
            _adminId,
            "Administrator",
            signingKey: wrongKey);

        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", invalidToken);

        var response = await _client.GetAsync("/api/Staff");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task CreateStaff_WithAdministratorToken_Returns201()
    {
        AuthenticateAs(_adminId, "Administrator");

        var response = await _client.PostAsJsonAsync(
            "/api/Staff",
            new
            {
                FullName = "Created Through HTTP",
                Email = "created@test.local",
                Password = "ValidPassword123!",
                Role = "Reviewer"
            });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    public void Dispose()
    {
        _client.Dispose();
        _server.Dispose();
    }
}
