using System;

namespace AISmokingDetection.Filters
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
    public sealed class SwaggerSecuritySchemeAttribute : Attribute
    {
        public string SchemeName { get; }

        public SwaggerSecuritySchemeAttribute(string schemeName)
        {
            SchemeName = schemeName;
        }
    }
}
