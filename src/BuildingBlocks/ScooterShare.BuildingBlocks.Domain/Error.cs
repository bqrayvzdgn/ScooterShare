using System.Diagnostics.CodeAnalysis;

namespace ScooterShare.BuildingBlocks.Domain;

/// <summary>How an error maps to HTTP: validation → 400, not found → 404, conflict → 409, business rule → 422.</summary>
public enum ErrorType
{
    Validation,
    NotFound,
    Conflict,
    BusinessRule,
    Unauthorized,
}

/// <summary>
/// A business rule violation, e.g. <c>rentals.vehicle_already_rented</c>. The code ends up in the
/// <c>type</c> field of the RFC 9457 problem details response.
/// </summary>
[SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Justification = "'Error' is the domain term used across the codebase (CLAUDE.md); the API is C#-only, VB interop is not a goal.")]
public sealed record Error(string Code, string Message, ErrorType Type)
{
    public static Error Validation(string code, string message) => new(code, message, ErrorType.Validation);

    public static Error NotFound(string code, string message) => new(code, message, ErrorType.NotFound);

    public static Error Conflict(string code, string message) => new(code, message, ErrorType.Conflict);

    public static Error BusinessRule(string code, string message) => new(code, message, ErrorType.BusinessRule);

    public static Error Unauthorized(string code, string message) => new(code, message, ErrorType.Unauthorized);
}
