using Microsoft.Extensions.Options;

namespace Xibalbalabs.Peek;

/// <summary>Validates <see cref="PeekOptions"/> so misconfiguration fails fast with a clear message.</summary>
public sealed class PeekOptionsValidator : IValidateOptions<PeekOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, PeekOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var failures = new List<string>();

        if (options.MaxSessions < 1)
        {
            failures.Add($"{nameof(PeekOptions.MaxSessions)} must be at least 1.");
        }

        if (options.EventQueueCapacity < 1)
        {
            failures.Add($"{nameof(PeekOptions.EventQueueCapacity)} must be at least 1.");
        }

        if (string.IsNullOrWhiteSpace(options.RoutePrefix)
            || options.RoutePrefix[0] != '/'
            || options.RoutePrefix.Length < 2
            || options.RoutePrefix[^1] == '/')
        {
            failures.Add($"{nameof(PeekOptions.RoutePrefix)} must start with '/', must not end with '/' and must not be just '/'.");
        }

        if (options.SlowQueryThreshold <= TimeSpan.Zero)
        {
            failures.Add($"{nameof(PeekOptions.SlowQueryThreshold)} must be greater than zero.");
        }

        if (options.NPlusOneThreshold < 2)
        {
            failures.Add($"{nameof(PeekOptions.NPlusOneThreshold)} must be at least 2.");
        }

        if (options.MaxQueriesPerRequest < 1)
        {
            failures.Add($"{nameof(PeekOptions.MaxQueriesPerRequest)} must be at least 1.");
        }

        if (options.MaxBodyBytes < 1)
        {
            failures.Add($"{nameof(PeekOptions.MaxBodyBytes)} must be at least 1.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
