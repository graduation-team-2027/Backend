using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Http;
using System.Security.Cryptography;
using System.Text;

namespace AISmokingDetection.Filters
{
    public sealed class AiServiceKeyAttribute : TypeFilterAttribute
    {
        public AiServiceKeyAttribute()
            : base(typeof(AiServiceKeyAuthorizationFilter))
        {
        }
    }

    public sealed class AiServiceKeyAuthorizationFilter : IAsyncAuthorizationFilter
    {
        private const string ServiceHeader = "X-AI-Service-Key";

        private readonly IConfiguration _configuration;

        public AiServiceKeyAuthorizationFilter(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        public Task OnAuthorizationAsync(AuthorizationFilterContext context)
        {
            var configuredKey = _configuration["AI:ServiceKey"];
            var providedKey = context.HttpContext.Request.Headers[ServiceHeader].ToString();

            if (string.IsNullOrWhiteSpace(configuredKey))
            {
                context.Result = new StatusCodeResult(
                    StatusCodes.Status503ServiceUnavailable);

                return Task.CompletedTask;
            }

            if (!IsValidServiceKey(configuredKey, providedKey))
            {
                context.Result = new UnauthorizedObjectResult(new
                {
                    message = "Invalid AI service authentication."
                });
            }

            return Task.CompletedTask;
        }

        private static bool IsValidServiceKey(
            string configuredKey,
            string providedKey)
        {
            if (string.IsNullOrWhiteSpace(providedKey))
            {
                return false;
            }

            var expectedBytes = Encoding.UTF8.GetBytes(configuredKey);
            var providedBytes = Encoding.UTF8.GetBytes(providedKey);

            return expectedBytes.Length == providedBytes.Length &&
                   CryptographicOperations.FixedTimeEquals(
                       expectedBytes,
                       providedBytes);
        }
    }
}
