using Xibalbalabs.Peek.Events;
using Xibalbalabs.Peek.Sql;

namespace Xibalbalabs.Peek.Core.Tests;

public class SqlNormalizerTests
{
    [Fact]
    public void Literals_numbers_and_parameters_are_removed()
    {
        var shape = SqlNormalizer.Normalize("SELECT * FROM Posts WHERE BlogId = @__p_0 AND Title = 'a''b' AND N = 42");

        Assert.Equal("select * from posts where blogid = ? and title = ? and n = ?", shape);
    }

    [Fact]
    public void Same_query_with_different_values_has_the_same_shape()
    {
        Assert.Equal(
            SqlNormalizer.Normalize("SELECT x FROM t WHERE id = 1 AND name = 'bob'"),
            SqlNormalizer.Normalize("select   x\nFROM t\n WHERE id = 927 AND name = 'alice'"));
    }

    [Fact]
    public void In_lists_of_any_length_collapse()
    {
        Assert.Equal(
            SqlNormalizer.Normalize("SELECT * FROM t WHERE id IN (@p0)"),
            SqlNormalizer.Normalize("SELECT * FROM t WHERE id IN (@p0, @p1, @p2, @p3)"));
    }

    [Fact]
    public void Comments_are_ignored()
    {
        Assert.Equal(
            SqlNormalizer.Normalize("SELECT 1 FROM t"),
            SqlNormalizer.Normalize("-- tag\nSELECT /* hint */ 1 FROM t"));
    }

    [Fact]
    public void Digits_inside_identifiers_are_kept()
    {
        var shape = SqlNormalizer.Normalize("SELECT t0.Id FROM T1 AS t0 WHERE t0.Id = 5");

        Assert.Equal("select t0.id from t1 as t0 where t0.id = ?", shape);
    }

    [Fact]
    public void Different_tables_have_different_shapes() =>
        Assert.NotEqual(SqlNormalizer.Normalize("SELECT * FROM a"), SqlNormalizer.Normalize("SELECT * FROM b"));

    [Fact]
    public void Postgres_casts_are_not_mistaken_for_parameters() =>
        Assert.Equal("select ?::int", SqlNormalizer.Normalize("SELECT $1::int"));
}

public class SqlFormatterTests
{
    [Fact]
    public void Major_clauses_go_on_their_own_lines()
    {
        var formatted = SqlFormatter.Format("SELECT a, b FROM t INNER JOIN u ON t.id = u.id WHERE a = 1 AND b = 2 ORDER BY a");

        Assert.Equal(
            "SELECT a, b\nFROM t\nINNER JOIN u\n  ON t.id = u.id\nWHERE a = 1\n  AND b = 2\nORDER BY a",
            formatted);
    }

    [Fact]
    public void String_literals_are_never_reformatted()
    {
        var formatted = SqlFormatter.Format("SELECT 'from   where' FROM t");

        Assert.Equal("SELECT 'from   where'\nFROM t", formatted);
    }

    [Fact]
    public void Substitute_replaces_known_parameters_by_type()
    {
        SqlParameterInfo[] parameters =
        [
            new("@id", "42", "Int32"),
            new("@name", "O'Brien", "String"),
            new("@gone", null, "String"),
            new("@flag", "True", "Boolean"),
        ];

        var sql = SqlFormatter.Substitute("WHERE id = @id AND name = @name AND x = @gone AND f = @flag", parameters);

        Assert.Equal("WHERE id = 42 AND name = 'O''Brien' AND x = NULL AND f = 1", sql);
    }

    [Fact]
    public void Substitute_does_not_confuse_prefixes_and_ignores_literals_and_unknowns()
    {
        SqlParameterInfo[] parameters = [new("@p1", "1", "Int32"), new("@p10", "10", "Int32")];

        var sql = SqlFormatter.Substitute("SELECT @p1, @p10, '@p1', @other", parameters);

        Assert.Equal("SELECT 1, 10, '@p1', @other", sql);
    }

    [Fact]
    public void Substitute_quotes_non_numeric_values_declared_numeric() =>
        Assert.Equal("x = 'abc'", SqlFormatter.Substitute("x = @a", [new SqlParameterInfo("@a", "abc", "Int32")]));

    [Fact]
    public void Sql_event_exposes_formatted_and_substituted_text()
    {
        var command = new SqlCommandEvent
        {
            CommandText = "SELECT * FROM t WHERE id = @id",
            Parameters = [new SqlParameterInfo("@id", "7", "Int32")],
        };

        Assert.Equal("SELECT *\nFROM t\nWHERE id = @id", command.FormattedText);
        Assert.Equal("SELECT *\nFROM t\nWHERE id = 7", command.TextWithParameters);
    }
}
