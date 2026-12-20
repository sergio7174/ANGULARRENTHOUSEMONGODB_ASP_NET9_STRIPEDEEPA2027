using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace backend_dotnet9.Services;

public static class JwtConfiguration
{
    private const string FallbackSecret = "dev-only-change-jwt-secret-in-env-min-32-chars!";

    public static string ResolveSecret(IConfiguration configuration)
    {
        return GetEnvironmentVariable("JWT_SECRET")
            ?? GetEnvironmentVariable("JWT_ACCESS_SECRET")
            ?? GetEnvironmentVariable("JWT_SECRETKEY")
            ?? configuration["JwtSettings:SecretKey"]
            ?? FallbackSecret;
    }

    public static string? ResolveIssuer(IConfiguration configuration)
    {
        return GetEnvironmentVariable("JWT_ISSUER")
            ?? configuration["JwtSettings:Issuer"];
    }

    public static string? ResolveAudience(IConfiguration configuration)
    {
        return GetEnvironmentVariable("JWT_AUDIENCE")
            ?? configuration["JwtSettings:Audience"];
    }

    public static SymmetricSecurityKey CreateSigningKey(IConfiguration configuration)
    {
        var secret = ResolveSecret(configuration).PadRight(32, '_');
        return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
    }

    private static string? GetEnvironmentVariable(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }
}
