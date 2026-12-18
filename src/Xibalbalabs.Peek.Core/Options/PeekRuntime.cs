using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Xibalbalabs.Peek;

/// <summary>
/// Default <see cref="IPeekRuntime"/>: enabled in Development, or when
/// <see cref="PeekOptions.AllowOutsideDevelopment"/> is set. Without a host environment it is disabled.
/// </summary>
public sealed class PeekRuntime : IPeekRuntime
{
    /// <summary>Creates the runtime from the host environment (may be <see langword="null"/>) and options.</summary>
    public PeekRuntime(IHostEnvironment? environment, IOptions<PeekOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        IsEnabled = options.Value.AllowOutsideDevelopment || environment?.IsDevelopment() == true;
    }

    /// <inheritdoc />
    public bool IsEnabled { get; }
}
