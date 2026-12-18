using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xibalbalabs.Peek.Events;
using Xibalbalabs.Peek.Pipeline;

namespace Xibalbalabs.Peek.AspNetCore.Tests;

public class PeekAnalysisAndExceptionTests
{
    private static async Task<JsonElement> DetailOfAsync(PeekTestHost peek, string path)
    {
        await PeekTestHost.WaitForAsync(() => peek.Store.GetAll().Any(s => s.IsCompleted && s.Title.EndsWith(path, StringComparison.Ordinal)));
        var id = peek.Store.GetAll().First(s => s.Title.EndsWith(path, StringComparison.Ordinal)).Id;
        var response = await peek.CreateClient().GetAsync($"/_peek/api/sessions/{id}");
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.Clone();
    }

    [Fact]
    public async Task Exception_thrown_by_the_endpoint_is_captured_with_frames_and_still_propagates()
    {
        await using var peek = await PeekTestHost.StartAsync(endpoints: app => app.Run(_ => throw new InvalidOperationException("kaboom")));

        await Assert.ThrowsAsync<InvalidOperationException>(() => peek.CreateClient().GetAsync("/fail"));
        var detail = await DetailOfAsync(peek, "/fail");

        var exception = detail.GetProperty("events").EnumerateArray().Single(e => e.GetProperty("type").GetString() == "exception");
        Assert.Equal("System.InvalidOperationException", exception.GetProperty("exceptionType").GetString());
        Assert.Equal("kaboom", exception.GetProperty("message").GetString());
        Assert.NotEmpty(exception.GetProperty("fingerprint").GetString()!);
        Assert.True(exception.GetProperty("stackFrames").GetArrayLength() > 0);
        Assert.Equal(1, detail.GetProperty("summary").GetProperty("exceptionCount").GetInt32());
    }

    [Fact]
    public async Task Exception_swallowed_by_an_exception_handler_downstream_is_still_captured()
    {
        await using var peek = await PeekTestHost.StartAsync(endpoints: app =>
        {
            app.UseExceptionHandler(handler => handler.Run(context =>
            {
                context.Response.StatusCode = StatusCodes.Status500InternalServerError;
                return Task.CompletedTask;
            }));
            app.Run(_ => throw new InvalidOperationException("handled elsewhere"));
        });

        var response = await peek.CreateClient().GetAsync("/handled");
        var detail = await DetailOfAsync(peek, "/handled");

        Assert.Equal(System.Net.HttpStatusCode.InternalServerError, response.StatusCode);
        var summary = detail.GetProperty("summary");
        Assert.Equal(500, summary.GetProperty("statusCode").GetInt32());
        Assert.Equal(1, summary.GetProperty("exceptionCount").GetInt32());
    }

    [Fact]
    public async Task Repeated_failures_are_grouped_by_fingerprint_in_the_exceptions_api()
    {
        await using var peek = await PeekTestHost.StartAsync(endpoints: app => app.Run(_ => throw new InvalidOperationException("same place")));
        var client = peek.CreateClient();

        await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetAsync("/a"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetAsync("/b"));
        await PeekTestHost.WaitForAsync(() => peek.Store.GetAll().Count(s => s.IsCompleted) == 2);

        var response = await client.GetAsync("/_peek/api/exceptions");
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        var group = Assert.Single(doc.RootElement.EnumerateArray());
        Assert.Equal(2, group.GetProperty("count").GetInt32());
        Assert.Equal("System.InvalidOperationException", group.GetProperty("exceptionType").GetString());
        Assert.Equal(2, group.GetProperty("occurrences").GetArrayLength());
        Assert.True(group.GetProperty("stackFrames").GetArrayLength() > 0);
    }

    [Fact]
    public async Task Exceptions_api_is_empty_when_nothing_failed()
    {
        await using var peek = await PeekTestHost.StartAsync();

        var response = await peek.CreateClient().GetAsync("/_peek/api/exceptions");

        Assert.Equal("[]", (await response.Content.ReadAsStringAsync()).Trim());
    }

    [Fact]
    public async Task N_plus_one_queries_produce_a_finding_visible_through_the_api()
    {
        await using var peek = await PeekTestHost.StartAsync(endpoints: app => app.Run(async context =>
        {
            var sink = context.RequestServices.GetRequiredService<IPeekSink>();
            var sessionId = Xibalbalabs.Peek.Sessions.PeekScope.Current!.Id;
            for (var i = 1; i <= 8; i++)
            {
                sink.TryWrite(new SqlCommandEvent
                {
                    SessionId = sessionId,
                    CommandText = "SELECT * FROM Posts WHERE BlogId = @id",
                    Parameters = [new SqlParameterInfo("@id", i.ToString(), "Int32")],
                });
            }

            await context.Response.WriteAsync("ok");
        }));

        await peek.CreateClient().GetAsync("/blogs");
        var detail = await DetailOfAsync(peek, "/blogs");

        var finding = Assert.Single(detail.GetProperty("findings").EnumerateArray());
        Assert.Equal("NPlusOne", finding.GetProperty("kind").GetString());
        Assert.Equal(1, detail.GetProperty("summary").GetProperty("findingCount").GetInt32());
        Assert.Equal(8, detail.GetProperty("summary").GetProperty("queryCount").GetInt32());

        var sql = detail.GetProperty("events").EnumerateArray().First(e => e.GetProperty("type").GetString() == "sql");
        Assert.Contains("\nFROM Posts", sql.GetProperty("formattedText").GetString(), StringComparison.Ordinal);
        Assert.EndsWith("BlogId = 1", sql.GetProperty("textWithParameters").GetString(), StringComparison.Ordinal);
    }
}

public class PeekDashboardAssetTests
{
    [Theory]
    [InlineData("/_peek/app.js", "javascript")]
    [InlineData("/_peek/app.css", "css")]
    public async Task Static_assets_are_served_with_the_right_content_type(string url, string expected)
    {
        await using var peek = await PeekTestHost.StartAsync();

        var response = await peek.CreateClient().GetAsync(url);

        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(expected, response.Content.Headers.ContentType?.MediaType, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unknown_or_traversal_assets_return_404()
    {
        await using var peek = await PeekTestHost.StartAsync();
        var client = peek.CreateClient();

        Assert.Equal(System.Net.HttpStatusCode.NotFound, (await client.GetAsync("/_peek/missing.js")).StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.NotFound, (await client.GetAsync("/_peek/..%2f..%2fsecret.txt")).StatusCode);
    }

    [Fact]
    public async Task Dashboard_responses_carry_hardening_headers()
    {
        await using var peek = await PeekTestHost.StartAsync();

        var page = await peek.CreateClient().GetAsync("/_peek/");
        var api = await peek.CreateClient().GetAsync("/_peek/api/sessions");

        Assert.Contains("script-src 'self'", page.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
        Assert.Contains("frame-ancestors 'none'", page.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
        Assert.Equal("nosniff", page.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("nosniff", api.Headers.GetValues("X-Content-Type-Options").Single());
    }
}
