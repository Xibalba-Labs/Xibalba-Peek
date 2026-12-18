using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xibalbalabs.Peek.Sessions;

namespace Xibalbalabs.Peek.AspNetCore.Tests;

internal sealed class PeekTestHost : IAsyncDisposable
{
    private PeekTestHost(IHost host) => Host = host;

    public IHost Host { get; }

    public ISessionStore Store => Host.Services.GetRequiredService<ISessionStore>();

    public HttpClient CreateClient() => Host.GetTestClient();

    public static async Task<PeekTestHost> StartAsync(
        string environment = "Development",
        Action<PeekOptions>? configure = null,
        IPAddress? remoteAddress = null,
        Action<IApplicationBuilder>? endpoints = null)
    {
        var host = await new HostBuilder()
            .UseEnvironment(environment)
            .ConfigureWebHost(web => web
                .UseTestServer()
                .ConfigureServices(s => s.AddPeek(configure))
                .Configure(app =>
                {
                    var address = remoteAddress ?? IPAddress.Loopback;
                    app.Use((context, next) =>
                    {
                        context.Connection.RemoteIpAddress = address;
                        return next();
                    });
                    app.UsePeek();
                    if (endpoints is not null)
                    {
                        endpoints(app);
                    }
                    else
                    {
                        app.Run(context => context.Response.WriteAsync("hello"));
                    }
                }))
            .StartAsync();
        return new PeekTestHost(host);
    }

    public static async Task WaitForAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("Condition was not met in time.");
            }

            await Task.Delay(10);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await Host.StopAsync();
        Host.Dispose();
    }
}
