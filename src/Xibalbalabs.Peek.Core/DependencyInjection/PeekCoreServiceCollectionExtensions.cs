using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Xibalbalabs.Peek;
using Xibalbalabs.Peek.Analysis;
using Xibalbalabs.Peek.Pipeline;
using Xibalbalabs.Peek.Redaction;
using Xibalbalabs.Peek.Sessions;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Registers the core Peek services.</summary>
public static class PeekCoreServiceCollectionExtensions
{
    /// <summary>
    /// Registers options (validated), the session store, event queue, background processor,
    /// broadcaster and redactor. Integration packages call this for you.
    /// </summary>
    public static IServiceCollection AddPeekCore(this IServiceCollection services, Action<PeekOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var builder = services.AddOptions<PeekOptions>();
        if (configure is not null)
        {
            builder.Configure(configure);
        }

        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<PeekOptions>, PeekOptionsValidator>());
        services.TryAddSingleton<ISessionStore, SessionStore>();
        services.TryAddSingleton<PeekEventChannel>();
        services.TryAddSingleton<IPeekSink>(sp => sp.GetRequiredService<PeekEventChannel>());
        services.TryAddSingleton<IPeekBroadcaster, PeekBroadcaster>();
        services.TryAddSingleton<Redactor>();
        services.TryAddSingleton<SessionAnalyzer>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFindingAnalyzer, NPlusOneAnalyzer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFindingAnalyzer, DuplicateQueryAnalyzer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFindingAnalyzer, SlowQueryAnalyzer>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFindingAnalyzer, TooManyQueriesAnalyzer>());
        services.TryAddSingleton<IPeekRuntime>(sp => new PeekRuntime(
            sp.GetService<Microsoft.Extensions.Hosting.IHostEnvironment>(),
            sp.GetRequiredService<IOptions<PeekOptions>>()));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<Microsoft.Extensions.Hosting.IHostedService, PeekEventProcessor>());
        return services;
    }
}
