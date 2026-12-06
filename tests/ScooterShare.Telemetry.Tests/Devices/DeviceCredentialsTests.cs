using ScooterShare.Telemetry.Contracts.Devices;

namespace ScooterShare.Telemetry.Tests.Devices;

[Trait("Category", "Unit")]
public sealed class DeviceCredentialsTests
{
    private const string Secret = "unit-test-provisioning-secret-0123456789";

    private static readonly Guid VehicleA = Guid.Parse("0193a8f2-0000-7000-8000-000000000001");
    private static readonly Guid VehicleB = Guid.Parse("0193a8f2-0000-7000-8000-000000000002");

    [Fact]
    public void DerivePassword_WithSameInputs_ReturnsSameValue()
    {
        // Act
        var first = DeviceCredentials.DerivePassword(Secret, VehicleA);
        var second = DeviceCredentials.DerivePassword(Secret, VehicleA);

        // Assert: the simulator and the Telemetry service compute it independently, so it must be deterministic
        first.ShouldBe(second);
    }

    [Fact]
    public void DerivePassword_ForDifferentVehicles_ReturnsDifferentValues()
    {
        // Act
        var a = DeviceCredentials.DerivePassword(Secret, VehicleA);
        var b = DeviceCredentials.DerivePassword(Secret, VehicleB);

        // Assert
        a.ShouldNotBe(b);
    }

    [Fact]
    public void DerivePassword_WithDifferentSecret_ReturnsDifferentValue()
    {
        // Act
        var original = DeviceCredentials.DerivePassword(Secret, VehicleA);
        var other = DeviceCredentials.DerivePassword(Secret + "x", VehicleA);

        // Assert
        original.ShouldNotBe(other);
    }

    [Fact]
    public void DerivePassword_Always_IsUrlSafeAndFullLength()
    {
        // Act
        var password = DeviceCredentials.DerivePassword(Secret, VehicleA);

        // Assert: 32 HMAC bytes in unpadded Base64Url are 43 characters, safe on any command line
        password.Length.ShouldBe(43);
        password.ShouldAllBe(c => char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_');
    }

    [Fact]
    public void DerivePassword_WithShortSecret_Throws()
    {
        // Act
        var act = () => DeviceCredentials.DerivePassword(new string('k', DeviceCredentials.MinSecretLength - 1), VehicleA);

        // Assert
        act.ShouldThrow<ArgumentException>();
    }

    [Fact]
    public void Username_Always_IsCanonicalLowerCaseGuid()
    {
        // Act
        var username = DeviceCredentials.Username(VehicleA);

        // Assert: the broker compares %u literally, so the format must never vary
        username.ShouldBe("0193a8f2-0000-7000-8000-000000000001");
    }
}
