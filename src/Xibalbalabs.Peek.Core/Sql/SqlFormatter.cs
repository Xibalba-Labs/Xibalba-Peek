using System.Globalization;
using System.Text.RegularExpressions;
using Xibalbalabs.Peek.Events;

namespace Xibalbalabs.Peek.Sql;

/// <summary>Display helpers for SQL: readable layout and copy-ready text with parameters substituted.</summary>
public static class SqlFormatter
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);

    private static readonly Regex Layout = new(
        @"(?<lit>'(?:[^']|'')*')"
        + @"|(?<ws>\s+)"
        + @"|(?<clause>\b(?:select|from|where|group\s+by|order\s+by|having|limit|offset|union\s+all|union|insert\s+into|values|update|set|delete\s+from|returning|output|(?:left|right|inner|full|cross)(?:\s+outer)?\s+join|join)\b)"
        + @"|(?<cont>\b(?:and|or|on)\b)",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase,
        Timeout);

    private static readonly Regex Tokens = new(
        @"(?<lit>'(?:[^']|'')*')|(?<![:\w])(?<param>[@:$]\w+)",
        RegexOptions.CultureInvariant,
        Timeout);

    private static readonly HashSet<string> NumericTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "Byte", "SByte", "Int16", "Int32", "Int64", "UInt16", "UInt32", "UInt64",
        "Decimal", "Double", "Single", "Currency", "VarNumeric",
    };

    /// <summary>Puts each major clause on its own line. String literals are left untouched.</summary>
    public static string Format(string sql)
    {
        ArgumentNullException.ThrowIfNull(sql);

        var formatted = Layout.Replace(sql, match =>
        {
            if (match.Groups["lit"].Success)
            {
                return match.Value;
            }

            if (match.Groups["ws"].Success)
            {
                return " ";
            }

            return match.Groups["clause"].Success ? "\n" + match.Value : "\n  " + match.Value;
        });

        return Regex.Replace(formatted, @" *\n", "\n", RegexOptions.CultureInvariant, Timeout).Trim();
    }

    /// <summary>
    /// Replaces named parameters in <paramref name="sql"/> with SQL literals so the text can be run
    /// as is. Parameters inside string literals and unknown names are left as they are.
    /// </summary>
    public static string Substitute(string sql, IReadOnlyList<SqlParameterInfo> parameters)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(parameters);
        if (parameters.Count == 0)
        {
            return sql;
        }

        var byName = new Dictionary<string, SqlParameterInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var parameter in parameters)
        {
            byName[Strip(parameter.Name)] = parameter;
        }

        return Tokens.Replace(sql, match =>
        {
            if (!match.Groups["param"].Success)
            {
                return match.Value;
            }

            return byName.TryGetValue(Strip(match.Groups["param"].Value), out var parameter)
                ? ToLiteral(parameter)
                : match.Value;
        });
    }

    private static string Strip(string name) => name.TrimStart('@', ':', '$');

    private static string ToLiteral(SqlParameterInfo parameter)
    {
        var value = parameter.Value;
        if (value is null)
        {
            return "NULL";
        }

        if (parameter.DbType is { } type)
        {
            if (NumericTypes.Contains(type) && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
            {
                return value;
            }

            if (type.Equals("Boolean", StringComparison.OrdinalIgnoreCase))
            {
                if (bool.TryParse(value, out var flag))
                {
                    return flag ? "1" : "0";
                }
            }
        }

        return "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";
    }
}
