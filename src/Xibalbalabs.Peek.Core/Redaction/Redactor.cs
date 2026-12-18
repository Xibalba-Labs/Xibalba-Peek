using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace Xibalbalabs.Peek.Redaction;

/// <summary>Masks sensitive values in headers, SQL parameters and JSON bodies before they are stored.</summary>
public sealed class Redactor
{
    /// <summary>The text that replaces a redacted value.</summary>
    public const string Mask = "[REDACTED]";

    private readonly HashSet<string> _headers;
    private readonly string[] _sensitiveFragments;

    /// <summary>Creates a redactor from the configured options.</summary>
    public Redactor(IOptions<PeekOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var value = options.Value;
        _headers = new HashSet<string>(value.RedactedHeaders, StringComparer.OrdinalIgnoreCase);
        _sensitiveFragments = [.. value.SensitiveNames.Where(n => !string.IsNullOrWhiteSpace(n))];
    }

    /// <summary>
    /// <see langword="true"/> when <paramref name="name"/> contains any configured sensitive fragment
    /// (case-insensitive).
    /// </summary>
    public bool IsSensitiveName(string? name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return false;
        }

        foreach (var fragment in _sensitiveFragments)
        {
            if (name.Contains(fragment, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Returns the header value, or <see cref="Mask"/> when the header is configured as redacted.</summary>
    public string RedactHeader(string name, string value)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(value);
        return _headers.Contains(name) ? Mask : value;
    }

    /// <summary>Copies headers into a case-insensitive dictionary, masking redacted ones. Repeated names are joined with a comma.</summary>
    public IReadOnlyDictionary<string, string> RedactHeaders(IEnumerable<KeyValuePair<string, string>> headers)
    {
        ArgumentNullException.ThrowIfNull(headers);
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in headers)
        {
            var safe = RedactHeader(name, value);
            result[name] = result.TryGetValue(name, out var existing) ? $"{existing},{safe}" : safe;
        }

        return result;
    }

    /// <summary>Returns the parameter value, or <see cref="Mask"/> when the parameter name looks sensitive. <see langword="null"/> stays <see langword="null"/>.</summary>
    public string? RedactParameter(string name, string? value)
    {
        ArgumentNullException.ThrowIfNull(name);
        return value is not null && IsSensitiveName(name) ? Mask : value;
    }

    /// <summary>
    /// Masks the value of every JSON property whose name looks sensitive, at any depth.
    /// Returns <see langword="null"/> when <paramref name="json"/> is not valid JSON so the caller
    /// can decide not to store it.
    /// </summary>
    public string? RedactJson(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(json);
        }
        catch (JsonException)
        {
            return null;
        }

        if (root is null)
        {
            return json;
        }

        Walk(root);
        return root.ToJsonString();
    }

    private void Walk(JsonNode node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var name in obj.Select(p => p.Key).ToList())
                {
                    if (IsSensitiveName(name))
                    {
                        obj[name] = Mask;
                    }
                    else if (obj[name] is { } child)
                    {
                        Walk(child);
                    }
                }

                break;
            case JsonArray array:
                foreach (var item in array)
                {
                    if (item is not null)
                    {
                        Walk(item);
                    }
                }

                break;
        }
    }
}
