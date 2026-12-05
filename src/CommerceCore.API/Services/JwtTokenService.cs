using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using CommerceCore.Application.DTOs;
using CommerceCore.Domain.Enums;
using Microsoft.IdentityModel.Tokens;

namespace CommerceCore.API.Services;

public sealed class JwtTokenService(IConfiguration configuration)
{
    public DevTokenResponseDto GenerateDevToken(string requestedRole, Guid tenantId)
    {
        var normalizedRole = AppRoles.All.FirstOrDefault(r =>
            string.Equals(r, requestedRole, StringComparison.OrdinalIgnoreCase))
            ?? AppRoles.Admin;

        var (fullName, email) = normalizedRole switch
        {
            AppRoles.Admin => ("Omar Hassan", "admin@commercecore.ai"),
            AppRoles.BranchManager => ("Nadia El-Sayed", "manager@commercecore.ai"),
            _ => ("Karim Mostafa", "cashier@commercecore.ai")
        };

        var jwtSection = configuration.GetSection("Jwt");
        var secretKey = jwtSection["SecretKey"]
            ?? throw new InvalidOperationException("Jwt:SecretKey is missing in configuration.");
        var issuer = jwtSection["Issuer"] ?? "CommerceCore.AI";
        var audience = jwtSection["Audience"] ?? "CommerceCore.Client";
        var expiryHours = int.TryParse(jwtSection["ExpiryHours"], out var hrs) ? hrs : 12;

        var expiresAt = DateTime.UtcNow.AddHours(expiryHours);
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, email),
            new(JwtRegisteredClaimNames.Email, email),
            new(ClaimTypes.Email, email),
            new(ClaimTypes.Name, fullName),
            new(ClaimTypes.Role, normalizedRole),
            new("tenant_id", tenantId.ToString())
        };

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: expiresAt,
            signingCredentials: credentials);

        var serialized = new JwtSecurityTokenHandler().WriteToken(token);

        return new DevTokenResponseDto(
            AccessToken: serialized,
            Role: normalizedRole,
            FullName: fullName,
            Email: email,
            TenantId: tenantId,
            ExpiresAtUtc: expiresAt);
    }
}
