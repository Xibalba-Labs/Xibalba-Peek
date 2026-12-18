using System.Text.RegularExpressions;

namespace Xibalbalabs.Peek.Sql;

/// <summary>
/// Reduces SQL text to its "shape" by removing literals, parameters, comments and formatting, so
/// repeated executions of the same query with different values compare equal.
/// </summary>
public static class SqlNormalizer
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);
    private const RegexOptions Options = RegexOptions.CultureInvariant;

    private static readonly Regex BlockComment = new(@"/\*.*?\*/", Options | RegexOptions.Singleline, Timeout);
    private static readonly Regex LineComment = new(@"--[^\r\n]*", Options, Timeout);
    private static readonly Regex StringLiteral = new(@"'(?:[^']|'')*'", Options, Timeout);
    private static readonly Regex HexLiteral = new(@"\b0x[0-9a-fA-F]+\b", Options, Timeout);
    private static readonly Regex NumberLiteral = new(@"(?<![\w.@$:])\d+(?:\.\d+)?(?!\w)", Options, Timeout);
    private static readonly Regex Parameter = new(@"(?<![:\w])[@:$]\w+", Options, Timeout);
    private static readonly Regex InList = new(@"\bin\s*\(\s*\?(?:\s*,\s*\?)*\s*\)", Options | RegexOptions.IgnoreCase, Timeout);
    private static readonly Regex Whitespace = new(@"\s+", Options, Timeout);

    /// <summary>Returns the lower-cased, literal-free shape of <paramref name="sql"/>.</summary>
    public static string Normalize(string sql)
    {
        ArgumentNullException.ThrowIfNull(sql);

        var text = BlockComment.Replace(sql, " ");
        text = LineComment.Replace(text, " ");
        text = StringLiteral.Replace(text, "?");
        text = HexLiteral.Replace(text, "?");
        text = NumberLiteral.Replace(text, "?");
        text = Parameter.Replace(text, "?");
        text = InList.Replace(text, "in (?)");
        text = Whitespace.Replace(text, " ").Trim();
        return text.ToLowerInvariant();
    }
}
