namespace TwitchDropsBot.Core.Platform.Shared.Exceptions;

public class TwitchAuthExpiredException : Exception
{
    public TwitchAuthExpiredException(string message) : base(message) { }
}

public class TwitchTransientException : Exception
{
    public TimeSpan? RetryAfter { get; }

    public TwitchTransientException(string message, TimeSpan? retryAfter = null, Exception? inner = null)
        : base(message, inner)
    {
        RetryAfter = retryAfter;
    }
}

public class TwitchGraphQlException : Exception
{
    public string OperationName { get; }
    public IReadOnlyList<string> Errors { get; }
    public bool PersistedQueryNotFound { get; }

    public TwitchGraphQlException(string operationName, IReadOnlyList<string> errors, bool persistedQueryNotFound = false)
        : base(BuildMessage(operationName, errors))
    {
        OperationName = operationName;
        Errors = errors?.ToArray() ?? Array.Empty<string>();
        PersistedQueryNotFound = persistedQueryNotFound;
    }

    private static string BuildMessage(string operationName, IReadOnlyList<string>? errors)
    {
        var details = errors is { Count: > 0 } ? string.Join("; ", errors) : "unknown error";
        return $"Twitch GraphQL operation '{operationName}' failed: {details}";
    }
}

public class WrongCategoryException : Exception
{
    public WrongCategoryException(string message) : base(message) { }
}
