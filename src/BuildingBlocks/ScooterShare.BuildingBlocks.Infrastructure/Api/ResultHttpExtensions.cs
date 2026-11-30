using Microsoft.AspNetCore.Http;
using ScooterShare.BuildingBlocks.Domain;

namespace ScooterShare.BuildingBlocks.Infrastructure.Api;

public static class ResultHttpExtensions
{
    /// <summary>
    /// Turns a business error into an RFC 9457 problem response. The error code (e.g.
    /// <c>identity.email_already_registered</c>) goes into <c>type</c>, so clients can branch on it
    /// without parsing the human-readable message.
    /// </summary>
    public static IResult ToProblem(this Error error)
    {
        ArgumentNullException.ThrowIfNull(error);

        var status = error.Type switch
        {
            ErrorType.Validation => StatusCodes.Status400BadRequest,
            ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            ErrorType.BusinessRule => StatusCodes.Status422UnprocessableEntity,
            _ => StatusCodes.Status500InternalServerError,
        };

        return Results.Problem(type: error.Code, detail: error.Message, statusCode: status);
    }
}
