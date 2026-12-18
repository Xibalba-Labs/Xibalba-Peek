# Xibalba Peek

[![CI](https://github.com/rafael-ceballos-xibalbalabs/Xibalba-Peek/actions/workflows/ci.yml/badge.svg)](https://github.com/rafael-ceballos-xibalbalabs/Xibalba-Peek/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

A zero-configuration, in-process diagnostics dashboard for ASP.NET Core development.
See your requests, EF Core SQL queries and exceptions live while you code, and get
automatic warnings for common problems such as N+1 queries.

> **Status:** early development, no release yet. The API will change until `v0.1.0`.

## Why

Understanding what your API is doing usually means scrolling noisy console logs, attaching a
SQL profiler, or running extra infrastructure (Seq, Jaeger, Aspire). Peek aims to be the
shortest path: add a package, call two methods, open `/_peek`.

## Planned usage

```csharp
builder.Services.AddPeek();

builder.Services.AddDbContext<AppDbContext>((sp, o) =>
    o.UseSqlServer(connectionString).AddPeek(sp));

var app = builder.Build();
app.UsePeek();   // then browse to /_peek
```

## Features (MVP roadmap)

- Live list of HTTP requests with timing and status
- EF Core SQL commands per request, with parameters, duration and copy-ready SQL
- Automatic findings: N+1, duplicate queries, slow queries
- Exceptions with app-code frames highlighted
- Safe by default: Development only, localhost only, sensitive data redacted

See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) and [docs/BACKLOG.md](docs/BACKLOG.md).

## Packages

| Package | Purpose |
|---|---|
| `Xibalbalabs.Peek.AspNetCore` | Middleware, dashboard and API (the one you install) |
| `Xibalbalabs.Peek.EntityFrameworkCore` | EF Core command capture |
| `Xibalbalabs.Peek.Core` | Event model, store and analyzers |

## Building from source

Requires the .NET 10 SDK (see `global.json`); the .NET 8 runtime is needed to run the net8.0 tests.

```powershell
dotnet build Xibalbalabs.Peek.slnx
dotnet test Xibalbalabs.Peek.slnx
```

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md). By participating you agree to the
[Code of Conduct](CODE_OF_CONDUCT.md).

## License

[MIT](LICENSE)
