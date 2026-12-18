using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xibalbalabs.Peek.Events;
using Xibalbalabs.Peek.Pipeline;
using Xibalbalabs.Peek.Redaction;
using Xibalbalabs.Peek.Sessions;

namespace Xibalbalabs.Peek.EntityFrameworkCore.Tests;

public sealed class PeekInterceptorTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly ListSink _sink = new();

    public PeekInterceptorTests()
    {
        _connection.Open();
        using var create = _connection.CreateCommand();
        create.CommandText = "CREATE TABLE Blogs (Id INTEGER PRIMARY KEY, Name TEXT NOT NULL); INSERT INTO Blogs VALUES (1, 'first');";
        create.ExecuteNonQuery();
    }

    public void Dispose() => _connection.Dispose();

    private ServiceProvider CreateServices(bool enabled = true)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IPeekSink>(_sink);
        services.AddPeekCore(o => o.AllowOutsideDevelopment = enabled);
        return services.BuildServiceProvider();
    }

    private TestDb CreateDb(IServiceProvider services) =>
        new(new DbContextOptionsBuilder<TestDb>().UseSqlite(_connection).AddPeek(services).Options);

    [Fact]
    public async Task Queries_inside_a_session_are_attached_to_it()
    {
        await using var services = CreateServices();
        await using var db = CreateDb(services);
        var session = new PeekSession("GET /blogs");

        using (PeekScope.Begin(session))
        {
            var blogs = await db.Blogs.ToListAsync();
            Assert.Single(blogs);
        }

        var sql = Assert.Single(_sink.Events.OfType<SqlCommandEvent>());
        Assert.Equal(session.Id, sql.SessionId);
        Assert.Contains("FROM \"Blogs\"", sql.CommandText, StringComparison.Ordinal);
        Assert.Equal(nameof(TestDb), sql.DbContextType);
        Assert.True(sql.Duration >= TimeSpan.Zero);
        Assert.False(sql.Failed);
    }

    [Fact]
    public void Synchronous_queries_are_captured_too()
    {
        using var services = CreateServices();
        using var db = CreateDb(services);
        using var scope = PeekScope.Begin(new PeekSession());

        _ = db.Blogs.ToList();

        Assert.Single(_sink.Events.OfType<SqlCommandEvent>());
    }

    [Fact]
    public async Task Non_query_commands_report_rows_affected()
    {
        await using var services = CreateServices();
        await using var db = CreateDb(services);
        using var scope = PeekScope.Begin(new PeekSession());

        await db.Database.ExecuteSqlRawAsync("UPDATE Blogs SET Name = 'renamed'");

        var sql = Assert.Single(_sink.Events.OfType<SqlCommandEvent>());
        Assert.Equal(1, sql.RowsAffected);
    }

    [Fact]
    public async Task Commands_outside_a_request_get_their_own_completed_session()
    {
        await using var services = CreateServices();
        await using var db = CreateDb(services);

        await db.Blogs.ToListAsync();

        var store = services.GetRequiredService<ISessionStore>();
        var session = Assert.Single(store.GetAll());
        Assert.True(session.IsCompleted);
        Assert.Contains("no request", session.Title, StringComparison.Ordinal);
        Assert.Equal(session.Id, Assert.Single(_sink.Events).SessionId);
    }

    [Fact]
    public async Task Sensitive_parameters_are_masked_and_others_kept()
    {
        await using var services = CreateServices();
        await using var db = CreateDb(services);
        using var scope = PeekScope.Begin(new PeekSession());

        await db.Database.ExecuteSqlRawAsync(
            "SELECT COUNT(*) FROM Blogs WHERE Name = @password OR Id = @id",
            new SqliteParameter("@password", "hunter2"),
            new SqliteParameter("@id", 1));

        var sql = Assert.Single(_sink.Events.OfType<SqlCommandEvent>());
        Assert.Equal(Redactor.Mask, sql.Parameters.Single(p => p.Name == "@password").Value);
        Assert.Equal("1", sql.Parameters.Single(p => p.Name == "@id").Value);
    }

    [Fact]
    public async Task Failed_commands_are_recorded_with_the_error()
    {
        await using var services = CreateServices();
        await using var db = CreateDb(services);
        using var scope = PeekScope.Begin(new PeekSession());

        await Assert.ThrowsAnyAsync<Exception>(() => db.Database.ExecuteSqlRawAsync("SELECT * FROM Missing"));

        var sql = Assert.Single(_sink.Events.OfType<SqlCommandEvent>());
        Assert.True(sql.Failed);
        Assert.Contains("Missing", sql.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Nothing_is_captured_when_peek_is_disabled()
    {
        await using var services = CreateServices(enabled: false);
        await using var db = CreateDb(services);
        using var scope = PeekScope.Begin(new PeekSession());

        await db.Blogs.ToListAsync();

        Assert.Empty(_sink.Events);
    }

    [Fact]
    public async Task Capture_failures_never_break_the_query()
    {
        await using var services = CreateServices();
        _sink.ThrowOnWrite = true;
        await using var db = CreateDb(services);
        using var scope = PeekScope.Begin(new PeekSession());

        var blogs = await db.Blogs.ToListAsync();

        Assert.Single(blogs);
    }

    [Fact]
    public void AddPeek_without_registered_services_leaves_queries_working()
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        using var db = new TestDb(new DbContextOptionsBuilder<TestDb>().UseSqlite(_connection).AddPeek(services).Options);

        Assert.Single(db.Blogs.ToList());
        Assert.Empty(_sink.Events);
    }

    private sealed class ListSink : IPeekSink
    {
        public List<PeekEvent> Events { get; } = [];

        public bool ThrowOnWrite { get; set; }

        public long DroppedCount => 0;

        public bool TryWrite(PeekEvent peekEvent)
        {
            if (ThrowOnWrite)
            {
                throw new InvalidOperationException("sink failure");
            }

            Events.Add(peekEvent);
            return true;
        }
    }
}

public sealed class Blog
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;
}

public sealed class TestDb(DbContextOptions<TestDb> options) : DbContext(options)
{
    public DbSet<Blog> Blogs => Set<Blog>();
}
