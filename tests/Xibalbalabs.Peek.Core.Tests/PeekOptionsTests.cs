using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Xibalbalabs.Peek.Pipeline;
using Xibalbalabs.Peek.Redaction;
using Xibalbalabs.Peek.Sessions;

namespace Xibalbalabs.Peek.Core.Tests;

public class PeekOptionsTests
{
    private static readonly PeekOptionsValidator Validator = new();

    [Fact]
    public void Defaults_are_valid() =>
        Assert.True(Validator.Validate(null, new PeekOptions()).Succeeded);

    [Theory]
    [InlineData(nameof(PeekOptions.MaxSessions))]
    [InlineData(nameof(PeekOptions.EventQueueCapacity))]
    [InlineData(nameof(PeekOptions.MaxQueriesPerRequest))]
    [InlineData(nameof(PeekOptions.MaxBodyBytes))]
    public void Non_positive_numbers_are_rejected(string property)
    {
        var options = new PeekOptions();
        typeof(PeekOptions).GetProperty(property)!.SetValue(options, 0);

        var result = Validator.Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains(property, result.FailureMessage, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("peek")]
    [InlineData("/")]
    [InlineData("/peek/")]
    public void Invalid_route_prefixes_are_rejected(string prefix)
    {
        var result = Validator.Validate(null, new PeekOptions { RoutePrefix = prefix });

        Assert.True(result.Failed);
    }

    [Fact]
    public void Thresholds_must_be_meaningful()
    {
        Assert.True(Validator.Validate(null, new PeekOptions { SlowQueryThreshold = TimeSpan.Zero }).Failed);
        Assert.True(Validator.Validate(null, new PeekOptions { NPlusOneThreshold = 1 }).Failed);
    }

    [Fact]
    public void Multiple_problems_are_all_reported()
    {
        var result = Validator.Validate(null, new PeekOptions { MaxSessions = 0, EventQueueCapacity = 0 });

        Assert.Contains(nameof(PeekOptions.MaxSessions), result.FailureMessage, StringComparison.Ordinal);
        Assert.Contains(nameof(PeekOptions.EventQueueCapacity), result.FailureMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void AddPeekCore_registers_the_core_services()
    {
        using var provider = new ServiceCollection()
            .AddPeekCore(o => o.MaxSessions = 5)
            .BuildServiceProvider();

        Assert.Equal(5, provider.GetRequiredService<ISessionStore>().Capacity);
        Assert.Same(provider.GetRequiredService<PeekEventChannel>(), provider.GetRequiredService<IPeekSink>());
        Assert.NotNull(provider.GetRequiredService<IPeekBroadcaster>());
        Assert.NotNull(provider.GetRequiredService<Redactor>());
        Assert.Contains(provider.GetServices<IHostedService>(), s => s is PeekEventProcessor);
    }

    [Fact]
    public void AddPeekCore_called_twice_does_not_duplicate_the_processor()
    {
        using var provider = new ServiceCollection().AddPeekCore().AddPeekCore().BuildServiceProvider();

        Assert.Single(provider.GetServices<IHostedService>().OfType<PeekEventProcessor>());
    }

    [Fact]
    public void Invalid_options_surface_when_services_are_resolved()
    {
        using var provider = new ServiceCollection()
            .AddPeekCore(o => o.MaxSessions = 0)
            .BuildServiceProvider();

        Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<ISessionStore>());
    }
}

public class PeekRuntimeTests
{
    private sealed class FakeEnvironment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "test";
        public string ContentRootPath { get; set; } = ".";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }

    [Theory]
    [InlineData("Development", false, true)]
    [InlineData("Production", false, false)]
    [InlineData("Production", true, true)]
    public void Enabled_only_in_development_unless_allowed(string environment, bool allow, bool expected)
    {
        var runtime = new PeekRuntime(
            new FakeEnvironment(environment),
            Options.Create(new PeekOptions { AllowOutsideDevelopment = allow }));

        Assert.Equal(expected, runtime.IsEnabled);
    }

    [Fact]
    public void Disabled_without_a_host_environment() =>
        Assert.False(new PeekRuntime(null, Options.Create(new PeekOptions())).IsEnabled);

    [Fact]
    public void Enabled_without_environment_when_explicitly_allowed() =>
        Assert.True(new PeekRuntime(null, Options.Create(new PeekOptions { AllowOutsideDevelopment = true })).IsEnabled);
}
