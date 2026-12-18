using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xibalbalabs.Peek.Events;
using Xibalbalabs.Peek.Redaction;
using Xibalbalabs.Peek.Sessions;

namespace Xibalbalabs.Peek.AspNetCore.Tests;

public class PeekCaptureTests
{
    private static RequestEvent RequestOf(PeekSession session) =>
        Assert.Single(session.Events.OfType<RequestEvent>());

    [Fact]
    public async Task Request_is_captured_in_a_completed_session()
    {
        await using var peek = await PeekTestHost.StartAsync();

        var response = await peek.CreateClient().GetAsync("/hello?x=1");
        await PeekTestHost.WaitForAsync(() => peek.Store.GetAll().Any(s => s.IsCompleted));

        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        var session = Assert.Single(peek.Store.GetAll());
        Assert.Equal("GET /hello", session.Title);
        var request = RequestOf(session);
        Assert.Equal("GET", request.Method);
        Assert.Equal("/hello", request.Path);
        Assert.Equal("?x=1", request.QueryString);
        Assert.Equal(200, request.StatusCode);
        Assert.Equal(session.Id, request.SessionId);
    }

    [Fact]
    public async Task Sensitive_headers_are_redacted()
    {
        await using var peek = await PeekTestHost.StartAsync();
        using var message = new HttpRequestMessage(HttpMethod.Get, "/hello");
        message.Headers.TryAddWithoutValidation("Authorization", "Bearer super-secret");
        message.Headers.TryAddWithoutValidation("X-Trace", "abc");

        await peek.CreateClient().SendAsync(message);
        await PeekTestHost.WaitForAsync(() => peek.Store.GetAll().Any(s => s.IsCompleted));

        var headers = RequestOf(peek.Store.GetAll().Single()).RequestHeaders;
        Assert.Equal(Redactor.Mask, headers["Authorization"]);
        Assert.Equal("abc", headers["X-Trace"]);
    }

    [Fact]
    public async Task Current_session_is_ambient_during_the_request()
    {
        Guid? seen = null;
        await using var peek = await PeekTestHost.StartAsync(endpoints: app => app.Run(async context =>
        {
            seen = PeekScope.Current?.Id;
            await Task.Yield();
            await context.Response.WriteAsync("ok");
        }));

        await peek.CreateClient().GetAsync("/x");

        Assert.Equal(peek.Store.GetAll().Single().Id, seen);
    }

    [Fact]
    public async Task Failed_request_is_recorded_as_500_and_the_exception_still_propagates()
    {
        await using var peek = await PeekTestHost.StartAsync(endpoints: app => app.Run(_ => throw new InvalidOperationException("boom")));

        await Assert.ThrowsAsync<InvalidOperationException>(() => peek.CreateClient().GetAsync("/fail"));
        await PeekTestHost.WaitForAsync(() => peek.Store.GetAll().Any(s => s.IsCompleted));

        Assert.Equal(500, RequestOf(peek.Store.GetAll().Single()).StatusCode);
    }

    [Fact]
    public async Task Peek_own_routes_are_not_captured()
    {
        await using var peek = await PeekTestHost.StartAsync();
        var client = peek.CreateClient();

        await client.GetAsync("/_peek/");
        await client.GetAsync("/_peek/api/sessions");
        await Task.Delay(100);

        Assert.Equal(0, peek.Store.Count);
    }

    [Fact]
    public async Task Nothing_is_captured_or_served_outside_development()
    {
        await using var peek = await PeekTestHost.StartAsync(environment: "Production");
        var client = peek.CreateClient();

        var app = await client.GetAsync("/hello");
        var dashboard = await client.GetAsync("/_peek/api/sessions");
        await Task.Delay(100);

        Assert.Equal("hello", await app.Content.ReadAsStringAsync());
        Assert.Equal("hello", await dashboard.Content.ReadAsStringAsync());
        Assert.Equal(0, peek.Store.Count);
    }

    [Fact]
    public async Task AllowOutsideDevelopment_enables_peek_in_production()
    {
        await using var peek = await PeekTestHost.StartAsync(
            environment: "Production",
            configure: o => o.AllowOutsideDevelopment = true);

        await peek.CreateClient().GetAsync("/hello");
        await PeekTestHost.WaitForAsync(() => peek.Store.Count == 1);
    }

    [Fact]
    public async Task Custom_route_prefix_is_honored()
    {
        await using var peek = await PeekTestHost.StartAsync(configure: o => o.RoutePrefix = "/diag");

        var response = await peek.CreateClient().GetAsync("/diag/api/sessions");

        Assert.Equal("application/json; charset=utf-8", response.Content.Headers.ContentType?.ToString());
    }

    [Fact]
    public void UsePeek_without_AddPeek_explains_the_problem()
    {
        var app = new ApplicationBuilder(new ServiceCollection().BuildServiceProvider());

        var error = Assert.Throws<InvalidOperationException>(() => app.UsePeek());

        Assert.Contains("AddPeek", error.Message, StringComparison.Ordinal);
    }
}
