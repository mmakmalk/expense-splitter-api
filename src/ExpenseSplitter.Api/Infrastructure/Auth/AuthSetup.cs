using ExpenseSplitter.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace ExpenseSplitter.Api.Infrastructure.Auth;

public static class AuthSetup
{
    /// <summary>A token that expired up to this long ago is still accepted (small clock differences between machines).</summary>
    private static readonly TimeSpan ClockSkew = TimeSpan.FromSeconds(30);

    public static IServiceCollection AddJwtAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton<AccessTokenIssuer>();
        services.AddSingleton<RefreshTokenIssuer>();
        services.AddSingleton<PasswordHashing>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>, TimeProvider>((bearer, jwt, time) =>
            {
                var settings = jwt.Value;
                bearer.MapInboundClaims = false; // keep "sub", "email", "name" as they are in the token
                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = settings.Issuer,
                    ValidAudience = settings.Audience,
                    IssuerSigningKey = AccessTokenIssuer.SigningKey(settings),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256], // reject "alg: none" and others
                    // NOTE: a custom LifetimeValidator (below) replaces the built-in check, so this flag
                    // alone does nothing. `expires is not null` in LifetimeValidator is what rejects tokens without exp.
                    RequireExpirationTime = true,
                    ClockSkew = ClockSkew,
                    NameClaimType = "name",
                    // Use the app's clock (TimeProvider), so tests can move time forward.
                    LifetimeValidator = (notBefore, expires, _, _) =>
                    {
                        var now = time.GetUtcNow().UtcDateTime;
                        return expires is not null
                            && now < expires.Value + ClockSkew
                            && (notBefore is null || now >= notBefore.Value - ClockSkew);
                    },
                };
            });

        services.AddAuthorization();
        return services;
    }
}
