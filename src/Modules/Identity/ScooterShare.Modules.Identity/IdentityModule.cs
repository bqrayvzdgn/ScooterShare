using System.Reflection;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using ScooterShare.BuildingBlocks.Infrastructure.Api;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging;
using ScooterShare.BuildingBlocks.Infrastructure.Persistence;
using ScooterShare.Modules.Identity.Features.GetMe;
using ScooterShare.Modules.Identity.Features.Login;
using ScooterShare.Modules.Identity.Features.Logout;
using ScooterShare.Modules.Identity.Features.Refresh;
using ScooterShare.Modules.Identity.Features.Register;
using ScooterShare.Modules.Identity.Infrastructure;

namespace ScooterShare.Modules.Identity;

/// <summary>
/// The only public type of the module (CLAUDE.md): the host calls <see cref="AddIdentityModule"/> and
/// <see cref="MapIdentityEndpoints"/> and knows nothing else about the inside.
/// </summary>
public static class IdentityModule
{
    /// <summary>Name of the module's <c>ActivitySource</c> and <c>Meter</c>; the host registers it with OpenTelemetry.</summary>
    public const string TelemetryName = "ScooterShare.Identity";

    /// <summary>The assembly the host scans for this module's integration event consumers (none yet).</summary>
    public static Assembly Assembly => typeof(IdentityModule).Assembly;

    /// <remarks>
    /// Requires <c>AddScooterShareAuthentication</c> (the shared <c>JwtOptions</c>) to be registered by the host.
    /// </remarks>
    public static IHostApplicationBuilder AddIdentityModule(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var postgres = builder.Configuration.GetConnectionString("Postgres")
            ?? throw new InvalidOperationException("Connection string 'Postgres' is missing.");

        var services = builder.Services;
        services.AddOptions<IdentityModuleOptions>()
            .BindConfiguration(IdentityModuleOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // Migrations first: the Outbox processor registered by AddModuleDbContext needs its tables.
        services.AddModuleMigrations<IdentityDbContext>();
        services.AddModuleDbContext<IdentityDbContext>(postgres);
        services.AddDomainEventMapper<UserRegisteredMapper>();

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<PasswordService>();
        services.AddSingleton<AccessTokenFactory>();

        services.AddScoped<RegisterHandler>();
        services.AddScoped<LoginHandler>();
        services.AddScoped<RefreshHandler>();
        services.AddScoped<LogoutHandler>();
        services.AddScoped<GetMeHandler>();

        return builder;
    }

    public static IEndpointRouteBuilder MapIdentityEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.MapEndpointsFromAssembly(Assembly);
    }
}
