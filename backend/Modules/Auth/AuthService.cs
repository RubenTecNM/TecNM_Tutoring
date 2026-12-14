using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using TecNM.Api.Core.Entities;
using TecNM.Api.Data;

namespace TecNM.Api.Modules.Auth;

public sealed record JwtSettings(
    string Issuer,
    string Audience,
    int LifetimeHours,
    SymmetricSecurityKey SigningKey);

public sealed class AuthService(
    TecNMDbContext dbContext,
    JwtSettings jwtSettings)
{
    public const string DefaultRole = "Pending";

    public async Task<SsoSignInResult> SignInFromLoginControlAsync(
        LoginControlUser identity,
        LoginControlSession centralSession,
        CancellationToken cancellationToken)
    {
        var microsoftEmail = NormalizeEmail(identity.MicrosoftEmail);
        var googleEmail = NormalizeEmail(identity.GoogleEmail);
        var primaryEmail = microsoftEmail ?? googleEmail;

        if (identity.Id == Guid.Empty || primaryEmail is null)
            return new(null, "invalid_identity");

        if (centralSession.Id == Guid.Empty || centralSession.ExpiresAt <= DateTimeOffset.UtcNow)
            return new(null, "expired_central_session");

        var fullName = BuildFullName(identity.FirstNames, identity.PaternalLastName, identity.MaternalLastName);

        var user = await dbContext.Users
            .SingleOrDefaultAsync(item => item.ExternalId == identity.Id, cancellationToken);

        if (user is null)
        {
            var candidateEmails = new[] { microsoftEmail, googleEmail }
                .Where(e => e is not null)
                .Cast<string>()
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            var matches = await dbContext.Users
                .Where(item => item.ExternalId == null
                    && (candidateEmails.Contains(item.Email.ToLower())
                        || candidateEmails.Contains(item.Username.ToLower())))
                .ToListAsync(cancellationToken);

            if (matches.Count > 1)
                return new(null, "ambiguous_account");

            user = matches.SingleOrDefault();
            if (user is not null)
            {
                user.ExternalId = identity.Id;
                user.Name = fullName;
                await dbContext.SaveChangesAsync(cancellationToken);
            }
            else
            {
                user = new User
                {
                    ExternalId = identity.Id,
                    Username = primaryEmail,
                    Email = primaryEmail,
                    Password = null,
                    Name = fullName,
                    Role = DefaultRole,
                    IsActive = true,
                    CreatedAt = DateTimeOffset.UtcNow
                };
                dbContext.Users.Add(user);
                await dbContext.SaveChangesAsync(cancellationToken);
            }
        }
        else if (!string.Equals(user.Name, fullName, StringComparison.Ordinal))
        {
            user.Name = fullName;
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        if (!user.IsActive)
            return new(null, "inactive_account");

        if (user.Role is not ("Admin" or "User" or "Reviewer" or "Pending"))
            return new(null, "module_forbidden");

        var maxLocalExpiry = DateTimeOffset.UtcNow.AddHours(jwtSettings.LifetimeHours);
        var expiresAt = centralSession.ExpiresAt < maxLocalExpiry ? centralSession.ExpiresAt : maxLocalExpiry;

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new("username", user.Username),
            new(JwtRegisteredClaimNames.Email, user.Email),
            new(JwtRegisteredClaimNames.Name, user.Name),
            new("role", user.Role),
            new("lc_uid", identity.Id.ToString()),
            new("lc_sid", centralSession.Id.ToString())
        };
        if (!string.IsNullOrWhiteSpace(user.DocenteClave))
            claims.Add(new Claim("docente_clave", user.DocenteClave));

        var token = new JwtSecurityToken(
            issuer: jwtSettings.Issuer,
            audience: jwtSettings.Audience,
            claims: claims,
            notBefore: DateTime.UtcNow,
            expires: expiresAt.UtcDateTime,
            signingCredentials: new SigningCredentials(
                jwtSettings.SigningKey,
                SecurityAlgorithms.HmacSha256));

        return new(
            new AuthSession(ToResponse(user), new JwtSecurityTokenHandler().WriteToken(token), expiresAt),
            null);
    }

    public UserResponse? GetCurrentUser(ClaimsPrincipal principal)
    {
        var idValue = principal.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
        var username = principal.FindFirst("username")?.Value;
        var email = principal.FindFirst(JwtRegisteredClaimNames.Email)?.Value;
        var name = principal.FindFirst(JwtRegisteredClaimNames.Name)?.Value;
        var role = principal.FindFirst("role")?.Value;

        if (!Guid.TryParse(idValue, out var id)
            || string.IsNullOrWhiteSpace(username)
            || string.IsNullOrWhiteSpace(email)
            || string.IsNullOrWhiteSpace(name)
            || role is not ("Admin" or "User" or "Reviewer" or "Pending"))
        {
            return null;
        }

        return new UserResponse(id, username, email, name, role);
    }

    private static string? NormalizeEmail(string? raw)
    {
        var trimmed = raw?.Trim().ToLowerInvariant();
        return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
    }

    private static string BuildFullName(string firstNames, string paternal, string? maternal)
    {
        var parts = new[] { firstNames?.Trim(), paternal?.Trim(), maternal?.Trim() }
            .Where(p => !string.IsNullOrWhiteSpace(p));
        var joined = string.Join(" ", parts);
        if (string.IsNullOrWhiteSpace(joined)) joined = "Usuario TecNM";
        return joined.Length > 160 ? joined[..160] : joined;
    }

    private static UserResponse ToResponse(User user) =>
        new(user.Id, user.Username, user.Email, user.Name, user.Role);
}
