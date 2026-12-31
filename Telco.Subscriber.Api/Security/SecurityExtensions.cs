using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

namespace Telco.Subscriber.Api.Security;

public static class SecurityExtensions
{
    public const string Read = "operations.read";
    public const string Assist = "operations.assist";

    public static void AddTelcoSecurity(this WebApplicationBuilder builder)
    {
        var authority = builder.Configuration["Authentication:Authority"]?.TrimEnd('/');
        var audience = builder.Configuration["Authentication:Audience"] ?? "telcocore-api";
        var requireHttps = !builder.Environment.IsDevelopment() ||
            builder.Configuration.GetValue("Authentication:RequireHttpsMetadata", true);

        if (!string.IsNullOrWhiteSpace(authority) &&
            (!Uri.TryCreate(authority, UriKind.Absolute, out var uri) ||
             (uri.Scheme != "https" && (requireHttps || uri.Scheme != "http"))))
            throw new InvalidOperationException("Authentication:Authority must be an HTTPS OIDC issuer (HTTP only in Development).");

        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                if (!string.IsNullOrWhiteSpace(authority))
                    options.Authority = authority;
                options.Audience = audience;
                options.RequireHttpsMetadata = requireHttps;
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidAudience = audience,
                    RequireSignedTokens = true,
                    ValidateIssuerSigningKey = true,
                    ValidateLifetime = true,
                    RequireExpirationTime = true,
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = "preferred_username",
                    RoleClaimType = "roles"
                };
            });
        builder.Services.AddAuthorization(options =>
        {
            options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
            options.AddPolicy(Read, policy => policy.RequireAuthenticatedUser().RequireRole("viewer", "operator", "admin"));
            options.AddPolicy(Assist, policy => policy.RequireAuthenticatedUser().RequireRole("operator", "admin"));
        });

        builder.Services.AddSwaggerGen(options =>
        {
            // Keycloak's OIDC discovery/authorization-code flow; no password grant or API-issued tokens.
            if (string.IsNullOrWhiteSpace(authority)) return;
            options.AddSecurityDefinition("oidc", new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.OpenIdConnect,
                OpenIdConnectUrl = new Uri(authority + "/.well-known/openid-configuration")
            });
            options.AddSecurityRequirement(new OpenApiSecurityRequirement
            {
                [new OpenApiSecurityScheme { Reference = new OpenApiReference
                    { Type = ReferenceType.SecurityScheme, Id = "oidc" } }] = new[] { "openid" }
            });
        });
    }
}
