// Services/TokenService.cs
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using backend_dotnet9.Models;
using Microsoft.IdentityModel.Tokens;

namespace backend_dotnet9.Services;

public class TokenService(IConfiguration configuration)
{
    public string GenerateToken(User user)
    {
        var credentials = new SigningCredentials(
            JwtConfiguration.CreateSigningKey(configuration),
            SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id ?? string.Empty),
            new("id", user.Id ?? string.Empty),
            new("role", user.Role ?? "user"),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        if (!string.IsNullOrWhiteSpace(user.Email))
        {
            claims.Add(new Claim(JwtRegisteredClaimNames.Email, user.Email));
        }

        var token = new JwtSecurityToken(
            issuer: JwtConfiguration.ResolveIssuer(configuration),
            audience: JwtConfiguration.ResolveAudience(configuration),
            claims: claims,
            expires: DateTime.UtcNow.AddDays(7),
            signingCredentials: credentials
        );

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}