using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace ScooterShare.BuildingBlocks.Infrastructure.Auth;

public static class AuthenticationExtensions
{
    /// <summary>Claim that carries the user id; the standard JWT name for "subject".</summary>
    public const string SubjectClaim = "sub";

    /// <summary>
    /// Registers JWT bearer authentication for the whole host.
    /// </summary>
    /// <remarks>
    /// JWT in one paragraph: after login the server hands out a signed token that says "this is user X, valid
    /// until time T". The client sends it in the <c>Authorization: Bearer</c> header and the server only has to
    /// check the signature and the expiry, with no database lookup per request. The price is that a token cannot
    /// be taken back before it expires, which is why access tokens live for minutes and a separate, revocable
    /// refresh token (stored in the database) is used to get new ones.
    /// </remarks>
    public static IServiceCollection AddScooterShareAuthentication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddOptions<JwtOptions>()
            .BindConfiguration(JwtOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();

        // The bearer options depend on JwtOptions, which is only available once configuration is bound.
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((bearer, jwt) =>
            {
                // Keep claim names exactly as issued ("sub" stays "sub" instead of becoming a long schema URL).
                bearer.MapInboundClaims = false;
                bearer.TokenValidationParameters = CreateValidationParameters(jwt.Value);
            });

        services.AddAuthorization();
        return services;
    }

    public static TokenValidationParameters CreateValidationParameters(JwtOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = options.Issuer,
            ValidateAudience = true,
            ValidAudience = options.Audience,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = CreateSigningKey(options),
            ClockSkew = options.ClockSkew,
            NameClaimType = SubjectClaim,
        };
    }

    public static SymmetricSecurityKey CreateSigningKey(JwtOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.SigningKey));
    }
}
