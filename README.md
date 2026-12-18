# Xibalba Peek

[![CI](https://github.com/rafael-ceballos-xibalbalabs/Xibalba-Peek/actions/workflows/ci.yml/badge.svg)](https://github.com/rafael-ceballos-xibalbalabs/Xibalba-Peek/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

A zero-configuration, in-process diagnostics dashboard for ASP.NET Core development.
See your requests, EF Core SQL queries and exceptions live while you code, and get
automatic warnings for common problems such as **N+1 queries**.

No Docker, no agent, no database, no OpenTelemetry setup: add a package, call two methods,
open `/_peek`.

![Live requests](docs/images/requests.jpg)

> **Status:** `v0.1.0` is the first MVP release. The API may still change before `1.0`.

## Quick start

```powershell
dotnet add package Xibalbalabs.Peek.AspNetCore
dotnet add package Xibalbalabs.Peek.EntityFrameworkCore   # only if you use EF Core
```

```csharp
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddPeek();

builder.Services.AddDbContext<AppDbContext>((sp, options) =>
    options.UseSqlServer(connectionString)
           .AddPeek(sp));                // capture EF Core commands

var app = builder.Build();

app.UsePeek();                           // add it early, then browse to /_peek
```

Run your app in `Development` and open `https://localhost:<port>/_peek`.

To try it without writing code, run the sample:

```powershell
dotnet run --project samples/Xibalbalabs.Peek.Samples.WebApi
```

It exposes a healthy endpoint, an intentional N+1, a slow query and an unhandled exception.

## What you get

### Live requests
Every request with method, path, status, duration, number of SQL queries and findings.
Filter by text or status, pause the stream, or show only requests with problems.

### Findings, detected for you
Analyzers run when each request completes:

| Finding | Meaning |
|---|---|
| **N+1** | The same query shape ran many times with different parameters (default: 5 or more). |
| **Duplicate query** | An identical query with identical parameters ran more than once. |
| **Slow query** | A query exceeded the threshold (default: 200 ms). |
| **Too many queries** | A request issued more SQL commands than the limit (default: 100). |

### Session detail with readable SQL
A timeline of the request, every SQL command and exceptions. SQL is formatted and highlighted, with
**Copy SQL** and **Copy with parameters** (values substituted, ready to run in your database tool).
Clicking a finding jumps to the queries that caused it.

![Session detail](docs/images/session-detail.jpg)

### Exceptions, grouped
Repeated failures are grouped by where they happen. Your code's frames are shown first and
framework frames are one click away. Exceptions swallowed by an exception-handling middleware
further down the pipeline are captured too.

![Exceptions](docs/images/exceptions.jpg)

## Configuration

All settings are optional.

```csharp
builder.Services.AddPeek(options =>
{
    options.MaxSessions = 200;
    options.SlowQueryThreshold = TimeSpan.FromMilliseconds(200);
    options.NPlusOneThreshold = 5;
    options.RoutePrefix = "/_peek";
    options.RedactedHeaders.Add("X-Internal-Token");
    options.SensitiveNames.Add("ssn");
});
```

| Option | Default | Description |
|---|---|---|
| `MaxSessions` | `200` | Sessions kept in memory; the oldest are evicted first. |
| `EventQueueCapacity` | `10000` | Queue between capture and processing. When full, events are dropped (never blocking your app). |
| `RoutePrefix` | `/_peek` | Where the dashboard is served. |
| `SlowQueryThreshold` | `200 ms` | Queries at or above this are reported as slow. |
| `NPlusOneThreshold` | `5` | Repetitions of one query shape that count as N+1. |
| `MaxQueriesPerRequest` | `100` | Requests with more SQL commands than this are flagged. |
| `RedactedHeaders` | `Authorization`, `Cookie`, ... | Header values replaced by `[REDACTED]`. |
| `SensitiveNames` | `password`, `token`, `key`, ... | Name fragments that mask SQL parameter values. |
| `AllowRemoteAccess` | `false` | Serve the dashboard to non-loopback clients (containers, tunnels). |
| `AllowOutsideDevelopment` | `false` | Enable Peek outside the Development environment. **Read the security notes first.** |

Invalid values fail fast with a clear message.

## Security and privacy

Peek captures request and SQL data, so it is built to be safe by default:

- **Development only.** `UsePeek()` and `AddPeek(sp)` do nothing in other environments.
- **Localhost only.** The dashboard rejects non-loopback clients and unexpected `Host` headers
  (which defeats DNS-rebinding), and rejects cross-origin state-changing requests.
- **Redaction.** Sensitive headers and parameters are masked before they are stored.
- **In memory only.** Nothing is written to disk and nothing leaves the process.
- **Hardened UI.** Captured data is rendered as text, never HTML, behind a strict Content Security Policy.
- **Never blocks your app.** Capture failures are swallowed and the event queue drops events when full.

Do not enable `AllowOutsideDevelopment` on a machine that serves real users.

## How it works

```
 request middleware ─┐
 EF Core interceptor ┼─► bounded queue ─► session store ─► analyzers ─► findings
 exception capture ──┘                         │
                                               └─► JSON API + Server-Sent Events ─► dashboard
```

See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) for the design and [docs/BACKLOG.md](docs/BACKLOG.md)
for the roadmap.

## Packages

| Package | Purpose |
|---|---|
| `Xibalbalabs.Peek.AspNetCore` | Middleware, dashboard and API (the one you install). |
| `Xibalbalabs.Peek.EntityFrameworkCore` | EF Core command capture. |
| `Xibalbalabs.Peek.Core` | Event model, store, analyzers and redaction. |
| `Xibalbalabs.Peek.Dashboard` | The embedded dashboard assets. |

Targets `net8.0` and `net10.0`.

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
