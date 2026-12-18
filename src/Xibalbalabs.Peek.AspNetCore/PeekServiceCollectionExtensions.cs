using Microsoft.Extensions.DependencyInjection.Extensions;
using Xibalbalabs.Peek;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Registers Xibalba Peek.</summary>
public static class PeekServiceCollectionExtensions
{
    /// <summary>
    /// Registers all Peek services. Safe to call in every environment: nothing is captured or
    /// served unless Peek is enabled (see <see cref="PeekOptions.AllowOutsideDevelopment"/>).
    /// </summary>
    public static IServiceCollection AddPeek(this IServiceCollection services, Action<PeekOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddPeekCore(configure);
    }
}
