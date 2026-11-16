namespace HomeInventory.Application.Common;

public enum ErrorType
{
    Validation,
    NotFound,
    Conflict,
    Unauthorized,
    Unavailable
}

public sealed record Error(string Code, string Message, ErrorType Type);
