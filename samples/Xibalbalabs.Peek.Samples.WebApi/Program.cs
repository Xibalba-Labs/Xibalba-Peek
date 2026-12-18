using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// 1. Register Peek. Nothing is captured or served outside Development.
builder.Services.AddPeek();

// A single open in-memory SQLite connection keeps the sample self-contained.
builder.Services.AddSingleton(_ =>
{
    var connection = new SqliteConnection("DataSource=:memory:");
    connection.Open();
    return connection;
});

// 2. Capture EF Core commands.
builder.Services.AddDbContext<SampleDb>((sp, options) =>
    options.UseSqlite(sp.GetRequiredService<SqliteConnection>()).AddPeek(sp));

var app = builder.Build();

// Seed with a context that is NOT instrumented, so startup does not clutter the dashboard.
using (var scope = app.Services.CreateScope())
{
    var connection = scope.ServiceProvider.GetRequiredService<SqliteConnection>();
    using var seedDb = new SampleDb(new DbContextOptionsBuilder<SampleDb>().UseSqlite(connection).Options);
    seedDb.Database.EnsureCreated();
    for (var i = 1; i <= 20; i++)
    {
        var blog = new Blog { Name = $"Blog {i}" };
        for (var p = 1; p <= 3; p++)
        {
            blog.Posts.Add(new Post { Title = $"Post {p} of blog {i}" });
        }

        seedDb.Blogs.Add(blog);
    }

    seedDb.SaveChanges();
}

// 3. Add Peek early in the pipeline, then browse to /_peek.
app.UsePeek();

app.MapGet("/", () => Results.Text("""
    Xibalba Peek sample. Open /_peek and try:

      /blogs              a healthy endpoint (1 query)
      /blogs/n-plus-one   an intentional N+1 (21 queries)
      /slow               a deliberately slow query
      /boom               an unhandled exception
    """));

app.MapGet("/blogs", async (SampleDb db) =>
    await db.Blogs
        .Select(b => new { b.Id, b.Name, PostCount = b.Posts.Count })
        .ToListAsync());

// The classic mistake: one query for the blogs, then one more per blog.
app.MapGet("/blogs/n-plus-one", async (SampleDb db) =>
{
    var blogs = await db.Blogs.ToListAsync();
    var result = new List<object>();
    foreach (var blog in blogs)
    {
        var posts = await db.Posts.Where(p => p.BlogId == blog.Id).ToListAsync();
        result.Add(new { blog.Id, blog.Name, PostCount = posts.Count });
    }

    return result;
});

app.MapGet("/slow", async (SampleDb db) =>
{
    var count = await db.Database
        .SqlQueryRaw<int>("WITH RECURSIVE c(x) AS (SELECT 1 UNION ALL SELECT x + 1 FROM c WHERE x < 3000000) SELECT COUNT(*) AS Value FROM c")
        .SingleAsync();
    return new { count };
});

app.MapGet("/boom", () =>
{
    throw new InvalidOperationException("This exception is thrown on purpose by the sample.");
});

app.Run();

public sealed class Blog
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public List<Post> Posts { get; } = [];
}

public sealed class Post
{
    public int Id { get; set; }

    public int BlogId { get; set; }

    public string Title { get; set; } = string.Empty;
}

public sealed class SampleDb(DbContextOptions<SampleDb> options) : DbContext(options)
{
    public DbSet<Blog> Blogs => Set<Blog>();

    public DbSet<Post> Posts => Set<Post>();
}
