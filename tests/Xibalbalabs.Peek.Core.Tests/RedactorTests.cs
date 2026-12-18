using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using Xibalbalabs.Peek.Redaction;

namespace Xibalbalabs.Peek.Core.Tests;

public class RedactorTests
{
    private static Redactor Create(Action<PeekOptions>? configure = null)
    {
        var options = new PeekOptions();
        configure?.Invoke(options);
        return new Redactor(Options.Create(options));
    }

    [Theory]
    [InlineData("password", true)]
    [InlineData("UserPassword", true)]
    [InlineData("access_token", true)]
    [InlineData("ApiKey", true)]
    [InlineData("client_secret", true)]
    [InlineData("name", false)]
    [InlineData("email", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsSensitiveName_matches_fragments_case_insensitively(string? name, bool expected) =>
        Assert.Equal(expected, Create().IsSensitiveName(name));

    [Fact]
    public void Default_redacted_headers_are_masked_case_insensitively()
    {
        var redactor = Create();

        Assert.Equal(Redactor.Mask, redactor.RedactHeader("authorization", "Bearer abc"));
        Assert.Equal(Redactor.Mask, redactor.RedactHeader("COOKIE", "a=b"));
        Assert.Equal("application/json", redactor.RedactHeader("Content-Type", "application/json"));
    }

    [Fact]
    public void Custom_redacted_headers_are_honored()
    {
        var redactor = Create(o => o.RedactedHeaders.Add("X-Tenant-Secret"));

        Assert.Equal(Redactor.Mask, redactor.RedactHeader("x-tenant-secret", "abc"));
    }

    [Fact]
    public void RedactHeaders_masks_and_joins_repeated_names()
    {
        var redactor = Create();

        var result = redactor.RedactHeaders(
        [
            new("Accept", "text/html"),
            new("accept", "application/json"),
            new("Authorization", "Bearer abc"),
        ]);

        Assert.Equal("text/html,application/json", result["Accept"]);
        Assert.Equal(Redactor.Mask, result["authorization"]);
    }

    [Fact]
    public void RedactParameter_masks_only_sensitive_names_and_keeps_null()
    {
        var redactor = Create();

        Assert.Equal(Redactor.Mask, redactor.RedactParameter("@Password", "hunter2"));
        Assert.Equal("42", redactor.RedactParameter("@Id", "42"));
        Assert.Null(redactor.RedactParameter("@Password", null));
    }

    [Fact]
    public void RedactJson_masks_sensitive_properties_at_any_depth()
    {
        const string Json = """
            {"user":"ana","password":"p1","profile":{"apiKey":"k","tags":[{"token":"t","ok":1}]},"count":3}
            """;

        var result = JsonNode.Parse(Create().RedactJson(Json)!)!;

        Assert.Equal("ana", (string?)result["user"]);
        Assert.Equal(Redactor.Mask, (string?)result["password"]);
        Assert.Equal(Redactor.Mask, (string?)result["profile"]!["apiKey"]);
        Assert.Equal(Redactor.Mask, (string?)result["profile"]!["tags"]![0]!["token"]);
        Assert.Equal(1, (int?)result["profile"]!["tags"]![0]!["ok"]);
        Assert.Equal(3, (int?)result["count"]);
    }

    [Fact]
    public void RedactJson_masks_non_string_values_too()
    {
        var result = JsonNode.Parse(Create().RedactJson("""{"secretNumbers":[1,2,3]}""")!)!;

        Assert.Equal(Redactor.Mask, (string?)result["secretNumbers"]);
    }

    [Fact]
    public void RedactJson_returns_null_for_invalid_json() =>
        Assert.Null(Create().RedactJson("{not json"));

    [Fact]
    public void RedactJson_handles_scalars_and_arrays()
    {
        var redactor = Create();

        Assert.Equal("42", redactor.RedactJson("42"));
        Assert.Equal("""[{"password":"[REDACTED]"}]""", redactor.RedactJson("""[{"password":"x"}]"""));
    }
}
