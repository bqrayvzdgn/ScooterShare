using ScooterShare.BuildingBlocks.Domain;

namespace ScooterShare.BuildingBlocks.Tests.Domain;

[Trait("Category", "Unit")]
public sealed class ResultTests
{
    private static readonly Error SampleError = Error.Conflict("rentals.vehicle_already_rented", "Vehicle is already rented.");

    [Fact]
    public void Success_WithoutValue_IsSuccessWithNoError()
    {
        // Act
        var result = Result.Success();

        // Assert
        result.IsSuccess.ShouldBeTrue();
        result.IsFailure.ShouldBeFalse();
        result.Error.ShouldBeNull();
    }

    [Fact]
    public void Failure_WithError_CarriesTheError()
    {
        // Act
        var result = Result.Failure(SampleError);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Error.ShouldBe(SampleError);
        result.Error.Type.ShouldBe(ErrorType.Conflict);
    }

    [Fact]
    public void Success_WithValue_ExposesValue()
    {
        // Act
        Result<int> result = 42;

        // Assert
        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(42);
    }

    [Fact]
    public void Value_OnFailedResult_Throws()
    {
        // Arrange
        Result<int> result = SampleError;

        // Act
        var exception = Should.Throw<InvalidOperationException>(() => result.Value);

        // Assert
        exception.Message.ShouldContain(SampleError.Code);
    }

    [Fact]
    public void Failure_WithNullError_Throws()
    {
        // Act / Assert
        Should.Throw<ArgumentNullException>(() => Result.Failure(null!));
        Should.Throw<ArgumentNullException>(() => Result.Failure<int>(null!));
    }

    [Fact]
    public void ImplicitConversion_FromError_ProducesFailure()
    {
        // Act
        Result result = SampleError;

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("rentals.vehicle_already_rented");
    }
}
