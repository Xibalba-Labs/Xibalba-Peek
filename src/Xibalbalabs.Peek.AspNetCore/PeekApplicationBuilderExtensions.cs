using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xibalbalabs.Peek;
using Xibalbalabs.Peek.AspNetCore.Capture;
using Xibalbalabs.Peek.AspNetCore.Dashboard;

namespace Microsoft.AspNetCore.Builder;

/// <summary>Adds the Peek dashboard and request capture to the pipeline.</summary>
public static class PeekApplicationBuilderExtensions
{
    /// <summary>
    /// Serves the dashboard under <see cref="PeekOptions.RoutePrefix"/> and captures requests that
    /// come after this call, so add it early. Does nothing unless Peek is enabled (Development, or
    /// <see cref="PeekOptions.AllowOutsideDevelopment"/>).
    /// </summary>
    /// <exception cref="InvalidOperationException"><c>AddPeek()</c> was not called.</exception>
    public static IApplicationBuilder UsePeek(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var runtime = app.ApplicationServices.GetService<IPeekRuntime>()
            ?? throw new InvalidOperationException("Peek services are not registered. Call services.AddPeek() before app.UsePeek().");

        if (!runtime.IsEnabled)
        {
            return app;
        }

        var options = app.ApplicationServices.GetRequiredService<IOptions<PeekOptions>>().Value;
        app.Map(options.RoutePrefix, branch => branch.UseMiddleware<PeekDashboardMiddleware>());
        app.UseMiddleware<PeekCaptureMiddleware>();
        return app;
    }
}
