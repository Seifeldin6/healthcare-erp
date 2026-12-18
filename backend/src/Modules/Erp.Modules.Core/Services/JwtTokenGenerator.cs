using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Erp.Modules.Core.Entities;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace Erp.Modules.Core.Services;

public static class AuthClaims
{
    public const string SecurityStamp = "sstamp";
    public const string SessionId = "sid";
    public const string BranchId = "branch_id";
    public const string DeviceId = "did";
}

public sealed class JwtTokenGenerator
{
    public const int DefaultAccessTokenMinutes = 15;

    private readonly IConfiguration _configuration;

    public JwtTokenGenerator(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public TimeSpan AccessTokenLifetime =>
        TimeSpan.FromMinutes(Math.Clamp(_configuration.GetValue<int?>("Jwt:AccessTokenMinutes") ?? DefaultAccessTokenMinutes, 1, 60));

    public string GenerateToken(User user, Guid? patientId = null, BranchSession? session = null)
    {
        var key = _configuration["Jwt:Key"]
            ?? throw new InvalidOperationException("Jwt:Key configuration is missing.");

        if (key.Length < 32)
            throw new InvalidOperationException("Jwt:Key must be at least 32 characters long.");

        var issuer = _configuration["Jwt:Issuer"]
            ?? throw new InvalidOperationException("Jwt:Issuer configuration is missing.");
        var audience = _configuration["Jwt:Audience"]
            ?? throw new InvalidOperationException("Jwt:Audience configuration is missing.");

        var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key));
        var credentials = new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Email, user.Email),
            new(ClaimTypes.Role, user.Role.ToString()),
            new(AuthClaims.SecurityStamp, user.SecurityStamp),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        if (user.TenantId.HasValue)
            claims.Add(new Claim("tenant_id", user.TenantId.Value.ToString()));

        if (patientId.HasValue)
            claims.Add(new Claim("patient_id", patientId.Value.ToString()));

        if (session is not null)
        {
            claims.Add(new Claim(AuthClaims.SessionId, session.Id.ToString()));
            if (session.BranchId.HasValue)
                claims.Add(new Claim(AuthClaims.BranchId, session.BranchId.Value.ToString()));
            if (session.DeviceId.HasValue)
                claims.Add(new Claim(AuthClaims.DeviceId, session.DeviceId.Value.ToString()));
        }

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.Add(AccessTokenLifetime),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
