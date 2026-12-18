using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Builder;

namespace Xibalbalabs.Peek.AspNetCore.Tests;

public class PeekDashboardTests
{
    private static async Task<JsonElement> GetJsonAsync(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        response.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.Clone();
    }

    private static async Task CaptureOneRequestAsync(PeekTestHost peek)
    {
        await peek.CreateClient().GetAsync("/hello");
        await PeekTestHost.WaitForAsync(() => peek.Store.GetAll().Any(s => s.IsCompleted));
    }

    [Fact]
    public async Task Root_serves_the_dashboard_page()
    {
        await using var peek = await PeekTestHost.StartAsync();

        var response = await peek.CreateClient().GetAsync("/_peek/");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("Xibalba Peek", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Prefix_without_trailing_slash_redirects()
    {
        await using var peek = await PeekTestHost.StartAsync();

        var response = await peek.CreateClient().GetAsync("/_peek");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/_peek/", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Sessions_endpoint_lists_summaries()
    {
        await using var peek = await PeekTestHost.StartAsync();
        await CaptureOneRequestAsync(peek);

        var list = await GetJsonAsync(peek.CreateClient(), "/_peek/api/sessions");

        var item = Assert.Single(list.EnumerateArray());
        Assert.Equal("GET /hello", item.GetProperty("title").GetString());
        Assert.Equal(200, item.GetProperty("statusCode").GetInt32());
        Assert.True(item.GetProperty("isCompleted").GetBoolean());
    }

    [Fact]
    public async Task Session_detail_includes_polymorphic_events()
    {
        await using var peek = await PeekTestHost.StartAsync();
        await CaptureOneRequestAsync(peek);
        var id = peek.Store.GetAll().Single().Id;

        var detail = await GetJsonAsync(peek.CreateClient(), $"/_peek/api/sessions/{id}");

        var ev = Assert.Single(detail.GetProperty("events").EnumerateArray());
        Assert.Equal("request", ev.GetProperty("type").GetString());
        Assert.Equal("/hello", ev.GetProperty("path").GetString());
        Assert.True(ev.GetProperty("durationMs").GetDouble() >= 0);
    }

    [Theory]
    [InlineData("/_peek/api/sessions/not-a-guid")]
    [InlineData("/_peek/api/sessions/00000000-0000-0000-0000-000000000001")]
    [InlineData("/_peek/api/unknown")]
    public async Task Unknown_api_targets_return_404(string url)
    {
        await using var peek = await PeekTestHost.StartAsync();

        var response = await peek.CreateClient().GetAsync(url);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Clear_empties_the_store()
    {
        await using var peek = await PeekTestHost.StartAsync();
        await CaptureOneRequestAsync(peek);

        var response = await peek.CreateClient().PostAsync("/_peek/api/clear", content: null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(0, peek.Store.Count);
    }

    [Fact]
    public async Task Clear_rejects_cross_origin_requests()
    {
        await using var peek = await PeekTestHost.StartAsync();
        await CaptureOneRequestAsync(peek);
        using var message = new HttpRequestMessage(HttpMethod.Post, "/_peek/api/clear");
        message.Headers.TryAddWithoutValidation("Origin", "https://evil.example");

        var response = await peek.CreateClient().SendAsync(message);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(1, peek.Store.Count);
    }

    [Fact]
    public async Task Non_loopback_clients_are_forbidden()
    {
        await using var peek = await PeekTestHost.StartAsync(remoteAddress: IPAddress.Parse("203.0.113.9"));

        var response = await peek.CreateClient().GetAsync("/_peek/api/sessions");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Remote_clients_are_allowed_when_configured()
    {
        await using var peek = await PeekTestHost.StartAsync(
            remoteAddress: IPAddress.Parse("203.0.113.9"),
            configure: o => o.AllowRemoteAccess = true);

        var response = await peek.CreateClient().GetAsync("/_peek/api/sessions");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Unexpected_host_header_is_forbidden()
    {
        await using var peek = await PeekTestHost.StartAsync();
        using var message = new HttpRequestMessage(HttpMethod.Get, "/_peek/api/sessions");
        message.Headers.Host = "evil.example";

        var response = await peek.CreateClient().SendAsync(message);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Stream_sends_a_snapshot_then_live_updates()
    {
        await using var peek = await PeekTestHost.StartAsync();
        await CaptureOneRequestAsync(peek);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        using var response = await peek.CreateClient().GetAsync("/_peek/api/stream", HttpCompletionOption.ResponseHeadersRead, cts.Token);
        await using var body = await response.Content.ReadAsStreamAsync(cts.Token);
        using var reader = new StreamReader(body);

        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);
        var snapshot = await ReadEventAsync(reader, "snapshot", cts.Token);
        Assert.Single(JsonDocument.Parse(snapshot).RootElement.EnumerateArray());

        await peek.CreateClient().GetAsync("/second");
        var update = await ReadEventAsync(reader, "update", cts.Token);
        Assert.Equal("SessionStarted", JsonDocument.Parse(update).RootElement.GetProperty("kind").GetString());
    }

    private static async Task<string> ReadEventAsync(StreamReader reader, string name, CancellationToken ct)
    {
        string? currentEvent = null;
        while (await reader.ReadLineAsync(ct) is { } line)
        {
            if (line.StartsWith("event: ", StringComparison.Ordinal))
            {
                currentEvent = line["event: ".Length..];
            }
            else if (line.StartsWith("data: ", StringComparison.Ordinal) && currentEvent == name)
            {
                return line["data: ".Length..];
            }
        }

        throw new InvalidOperationException($"Stream ended before a '{name}' event arrived.");
    }
}
