using System.Reflection;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using ScooterShare.BuildingBlocks.Infrastructure.Api;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging;
using ScooterShare.BuildingBlocks.Infrastructure.Persistence;
using ScooterShare.Modules.Billing.Contracts;
using ScooterShare.Modules.Billing.Features.AddPaymentMethod;
using ScooterShare.Modules.Billing.Features.ListPaymentMethods;
using ScooterShare.Modules.Billing.Infrastructure;
using ScooterShare.Modules.Billing.IntegrationEventHandlers;
using ScooterShare.Modules.Billing.Payments;
using ScooterShare.Modules.Billing.Seeding;

namespace ScooterShare.Modules.Billing;

/// <summary>
/// The only public type of the module (CLAUDE.md): the host calls <see cref="AddBillingModule"/> and
/// <see cref="MapBillingEndpoints"/> and knows nothing else about the inside.
/// </summary>
public static class BillingModule
{
    /// <summary>Name of the module's <c>ActivitySource</c> and <c>Meter</c>; the host registers it with OpenTelemetry.</summary>
    public const string TelemetryName = "ScooterShare.Billing";

    /// <summary>The assembly the host scans for this module's integration event consumers.</summary>
    public static Assembly Assembly => typeof(BillingModule).Assembly;

    public static IHostApplicationBuilder AddBillingModule(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var postgres = builder.Configuration.GetConnectionString("Postgres")
            ?? throw new InvalidOperationException("Connection string 'Postgres' is missing.");

        var services = builder.Services;
        services.AddOptions<BillingSeedOptions>().BindConfiguration(BillingSeedOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<FakePaymentProviderOptions>().BindConfiguration(FakePaymentProviderOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();

        // Hosted services start in registration order: migrations first, then the default plan.
        services.AddModuleMigrations<BillingDbContext>();
        services.AddHostedService<BillingSeedService>();
        services.AddModuleDbContext<BillingDbContext>(postgres);
        services.AddDomainEventMapper<PaymentAuthorizedMapper>();
        services.AddDomainEventMapper<PaymentAuthorizationFailedMapper>();

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<FakePaymentProvider>();
        services.AddSingleton<IPaymentProvider>(sp => sp.GetRequiredService<FakePaymentProvider>());
        services.AddScoped<IBillingModuleApi, BillingModuleApi>();
        services.AddScoped<PreAuthorizationRelease>();
        services.AddScoped<AddPaymentMethodHandler>();
        services.AddScoped<ListPaymentMethodsHandler>();

        return builder;
    }

    /// <summary>Maps <c>/payment-methods</c>. Pricing plans have no endpoint yet (roles come in Faz 6).</summary>
    public static IEndpointRouteBuilder MapBillingEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.MapEndpointsFromAssembly(Assembly);
    }
}
