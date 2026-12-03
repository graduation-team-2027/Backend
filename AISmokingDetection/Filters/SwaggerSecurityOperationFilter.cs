using Microsoft.AspNetCore.Authorization;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace AISmokingDetection.Filters
{
    public sealed class SwaggerSecurityOperationFilter : IOperationFilter
    {
        public void Apply(OpenApiOperation operation, OperationFilterContext context)
        {
            var method = context.MethodInfo;
            var controller = method.DeclaringType;

            var methodScheme = method
                .GetCustomAttributes(typeof(SwaggerSecuritySchemeAttribute), true)
                .OfType<SwaggerSecuritySchemeAttribute>()
                .FirstOrDefault();

            var controllerScheme = controller?
                .GetCustomAttributes(typeof(SwaggerSecuritySchemeAttribute), true)
                .OfType<SwaggerSecuritySchemeAttribute>()
                .FirstOrDefault();

            var scheme = methodScheme ?? controllerScheme;

            if (scheme != null)
            {
                AddSecurity(operation, scheme.SchemeName, context);
                return;
            }

            var requiresAiServiceKey =
                method.IsDefined(typeof(AiServiceKeyAttribute), true) ||
                controller?.IsDefined(typeof(AiServiceKeyAttribute), true) == true;

            if (requiresAiServiceKey)
            {
                AddSecurity(operation, "AiServiceKey", context);
                return;
            }

            var allowsAnonymous =
                method.IsDefined(typeof(AllowAnonymousAttribute), true) ||
                controller?.IsDefined(typeof(AllowAnonymousAttribute), true) == true;

            if (allowsAnonymous)
            {
                return;
            }

            var requiresAuthorization =
                method.IsDefined(typeof(AuthorizeAttribute), true) ||
                controller?.IsDefined(typeof(AuthorizeAttribute), true) == true;

            if (requiresAuthorization)
            {
                AddSecurity(operation, "Bearer", context);
            }
        }

        private static void AddSecurity(
            OpenApiOperation operation,
            string schemeName,
            OperationFilterContext context)
        {
            operation.Security =
            [
                new OpenApiSecurityRequirement
                {
                    [new OpenApiSecuritySchemeReference(
                        schemeName,
                        context.Document)] = []
                }
            ];
        }
    }
}
