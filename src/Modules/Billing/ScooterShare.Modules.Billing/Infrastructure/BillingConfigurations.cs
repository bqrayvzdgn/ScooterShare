using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ScooterShare.BuildingBlocks.Infrastructure.Persistence;
using ScooterShare.Modules.Billing.Domain;

namespace ScooterShare.Modules.Billing.Infrastructure;

internal sealed class PricingPlanConfiguration : IEntityTypeConfiguration<PricingPlan>
{
    public void Configure(EntityTypeBuilder<PricingPlan> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("pricing_plans");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Currency).HasMaxLength(3).IsFixedLength().IsRequired();
        builder.Property(p => p.PreAuthorizationMinor).HasColumnName("preauth_minor");
        builder.HasIndex(p => new { p.VehicleTypeId, p.ValidFrom });
        builder.Ignore(p => p.UnlockFee);
        builder.Ignore(p => p.PerMinute);
        builder.Ignore(p => p.PreAuthorization);
        builder.Ignore(p => p.DomainEvents);
    }
}

internal sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("customers");
        builder.HasKey(c => c.UserId);
        builder.Property(c => c.UserId).ValueGeneratedNever();
    }
}

internal sealed class PaymentMethodConfiguration : IEntityTypeConfiguration<PaymentMethod>
{
    public const string TokenIndexName = "ux_payment_methods_user_token";
    public const string DefaultIndexName = "ux_payment_methods_user_default";

    public void Configure(EntityTypeBuilder<PaymentMethod> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("payment_methods");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.ProviderToken).HasMaxLength(PaymentMethod.MaxTokenLength).IsRequired();
        builder.Property(m => m.Brand).HasMaxLength(PaymentMethod.MaxBrandLength).IsRequired();
        builder.Property(m => m.Last4).HasMaxLength(PaymentMethod.Last4Length).IsFixedLength().IsRequired();

        // Adding the same card twice returns the first row; two concurrent "first card" requests cannot both become
        // the default.
        builder.HasIndex(m => new { m.UserId, m.ProviderToken }).IsUnique().HasDatabaseName(TokenIndexName);
        builder.HasIndex(m => m.UserId).IsUnique().HasFilter("is_default").HasDatabaseName(DefaultIndexName);
    }
}

internal sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public const string RentalIndexName = "ux_payments_rental_id";

    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("payments");
        builder.HasKey(p => p.Id);

        // One payment per rental: a second RentalRequested for the same rental cannot place a second hold (K28).
        builder.HasIndex(p => p.RentalId).IsUnique().HasDatabaseName(RentalIndexName);
        builder.HasIndex(p => p.IdempotencyKey).IsUnique();

        builder.Property(p => p.Status).HasConversion<SnakeCaseEnumConverter<PaymentStatus>>().HasMaxLength(20).IsRequired();
        builder.Property(p => p.Currency).HasMaxLength(3).IsFixedLength();
        builder.Property(p => p.ProviderRef).HasMaxLength(Payment.MaxProviderRefLength);
        builder.Property(p => p.FailureReason).HasMaxLength(Payment.MaxReasonLength);
        builder.Property(p => p.IdempotencyKey).HasMaxLength(Payment.MaxProviderRefLength).IsRequired();

        // xmin: release (4.1) and capture (4.6) may race on the same row; EF adds "WHERE xmin = <value read>".
        builder.Property<uint>("xmin").IsRowVersion();

        builder.Ignore(p => p.DomainEvents);
    }
}
