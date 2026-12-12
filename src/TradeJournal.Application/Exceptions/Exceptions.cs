namespace TradeJournal.Application.Exceptions;

/// <summary>The current user may not perform the request (maps to HTTP 403).</summary>
public sealed class ForbiddenException : Exception
{
    public ForbiddenException()
        : this("You are not allowed to do that.")
    {
    }

    public ForbiddenException(string message)
        : base(message)
    {
    }

    public ForbiddenException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

public sealed class NotFoundException : Exception
{
    public NotFoundException()
        : this("The item was not found.")
    {
    }

    public NotFoundException(string message)
        : base(message)
    {
    }

    public NotFoundException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>A business rule refused the request (for example demoting the last admin).</summary>
public sealed class BusinessRuleException : Exception
{
    public BusinessRuleException()
        : this("The request breaks a business rule.")
    {
    }

    public BusinessRuleException(string message)
        : base(message)
    {
    }

    public BusinessRuleException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>The request failed validation. <see cref="Errors"/> maps property names to messages.</summary>
public sealed class RequestValidationException : Exception
{
    public RequestValidationException()
        : this(new Dictionary<string, string[]>())
    {
    }

    public RequestValidationException(string message)
        : base(message)
    {
        Errors = new Dictionary<string, string[]>();
    }

    public RequestValidationException(string message, Exception innerException)
        : base(message, innerException)
    {
        Errors = new Dictionary<string, string[]>();
    }

    public RequestValidationException(IReadOnlyDictionary<string, string[]> errors)
        : base(BuildMessage(errors))
    {
        Errors = errors;
    }

    public IReadOnlyDictionary<string, string[]> Errors { get; }

    private static string BuildMessage(IReadOnlyDictionary<string, string[]> errors) =>
        errors.Count == 0 ? "The request is not valid." : string.Join(" ", errors.SelectMany(e => e.Value));
}

/// <summary>Someone else changed the item since it was loaded (optimistic concurrency).</summary>
public sealed class ConcurrencyException : Exception
{
    public ConcurrencyException()
        : this("This item was changed somewhere else. Reload and try again.")
    {
    }

    public ConcurrencyException(string message)
        : base(message)
    {
    }

    public ConcurrencyException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
