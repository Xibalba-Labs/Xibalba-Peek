using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xibalbalabs.Peek;
using Xibalbalabs.Peek.EntityFrameworkCore;
using Xibalbalabs.Peek.Pipeline;
using Xibalbalabs.Peek.Redaction;
using Xibalbalabs.Peek.Sessions;

namespace Microsoft.EntityFrameworkCore;

/// <summary>Adds Peek command capture to a <see cref="DbContext"/>.</summary>
public static class PeekDbContextOptionsBuilderExtensions
{
    /// <summary>
    /// Captures SQL commands for Peek. Does nothing unless Peek is enabled, so it is safe to leave in
    /// production code. Requires <c>services.AddPeek()</c>.
    /// </summary>
    /// <param name="builder">The options builder.</param>
    /// <param name="serviceProvider">The application service provider, for example the one passed to <c>AddDbContext</c>.</param>
    public static DbContextOptionsBuilder AddPeek(this DbContextOptionsBuilder builder, IServiceProvider serviceProvider)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(serviceProvider);

        var runtime = serviceProvider.GetService<IPeekRuntime>();
        if (runtime is null || !runtime.IsEnabled)
        {
            return builder;
        }

        return builder.AddInterceptors(new PeekDbCommandInterceptor(
            serviceProvider.GetRequiredService<IPeekSink>(),
            serviceProvider.GetRequiredService<ISessionStore>(),
            serviceProvider.GetRequiredService<IPeekBroadcaster>(),
            serviceProvider.GetRequiredService<Redactor>()));
    }

    /// <inheritdoc cref="AddPeek(DbContextOptionsBuilder, IServiceProvider)"/>
    public static DbContextOptionsBuilder<TContext> AddPeek<TContext>(
        this DbContextOptionsBuilder<TContext> builder, IServiceProvider serviceProvider)
        where TContext : DbContext
    {
        AddPeek((DbContextOptionsBuilder)builder, serviceProvider);
        return builder;
    }
}
