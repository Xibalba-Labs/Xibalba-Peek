# Xibalba Peek — Architecture (MVP)

Root namespace: `Xibalbalabs.Peek`

Xibalba Peek is a zero-configuration, in-process diagnostics dashboard for ASP.NET Core
development. Add a package, call two extension methods, open `/_peek`.

## 1. Goals and non-goals

**Goals (MVP)**
- Show HTTP requests, EF Core SQL commands and unhandled exceptions live, correlated per request.
- Detect common data-access problems automatically (N+1, duplicate queries, slow queries).
- Zero external infrastructure: no Docker, no database, no agent, no OpenTelemetry setup.
- Safe by default: Development only, loopback only, sensitive data redacted.

**Non-goals (MVP)**
- Production monitoring, long-term storage, distributed tracing across services.
- Non-EF data access (Dapper/ADO.NET), outgoing HttpClient, ILogger capture (post-MVP).
- Replacing Seq / Aspire Dashboard. Peek complements them for the inner dev loop.

## 2. Solution layout

```
Xibalba-Peek/
├─ src/
│  ├─ Xibalbalabs.Peek.Core/                 # Domain model, store, analysis, no ASP.NET dependency
│  ├─ Xibalbalabs.Peek.AspNetCore/           # Middleware, DI, endpoints, hosts the UI
│  ├─ Xibalbalabs.Peek.EntityFrameworkCore/  # DbCommandInterceptor
│  └─ Xibalbalabs.Peek.Dashboard/            # Embedded static UI assets (RCL-style, no Node build)
├─ tests/
│  ├─ Xibalbalabs.Peek.Core.Tests/
│  ├─ Xibalbalabs.Peek.AspNetCore.Tests/
│  └─ Xibalbalabs.Peek.EntityFrameworkCore.Tests/
├─ samples/
│  └─ Xibalbalabs.Peek.Samples.WebApi/       # Demo API with an intentional N+1 and an exception
├─ docs/
├─ Directory.Build.props  Directory.Packages.props  global.json  .editorconfig
└─ Xibalbalabs.Peek.slnx
```

Dependency direction (no cycles):

```
Dashboard ──► (static assets only)
AspNetCore ──► Core, Dashboard
EntityFrameworkCore ──► Core
Core ──► (BCL + Microsoft.Extensions.* abstractions only)
```

NuGet packages shipped: `Xibalbalabs.Peek.AspNetCore` (the one users install; bundles Core and
Dashboard) and `Xibalbalabs.Peek.EntityFrameworkCore`.

Target frameworks: `net8.0;net10.0` (current LTS releases; confirm at implementation time).

## 3. Core concepts

| Concept | Description |
|---|---|
| `PeekSession` | One captured unit of work, normally one HTTP request. Has an id, start/end, and child events. |
| `PeekEvent` (abstract) | Base for captured events: `Id`, `SessionId`, `Timestamp`, `Duration`. |
| `RequestEvent` | Method, path, query, status, headers/body (redacted), user claims summary. |
| `SqlCommandEvent` | Command text, parameters, normalized text, duration, rows affected, DbContext type, error. |
| `ExceptionEvent` | Type, message, parsed stack frames (app vs framework), fingerprint, inner exceptions. |
| `Finding` | Result of an analyzer: kind, severity, message, related event ids. |

### Capture pipeline

```
 ASP.NET middleware ─┐
 EF interceptor ─────┼─► IPeekSink (bounded Channel<PeekEvent>) ─► SessionStore (ring buffer)
 Exception handler ──┘                                              │
                                                                    ├─► Analyzers ─► Findings
                                                                    └─► IPeekBroadcaster ─► SSE clients
```

- **Correlation**: the middleware opens a session and stores its id in an `AsyncLocal`
  (`PeekScope`) and in `Activity` baggage. The EF interceptor reads `PeekScope.Current`;
  commands outside any request go to a synthetic "background" session.
- **Back-pressure**: capture writes to a bounded `Channel` and never blocks the app. If full,
  events are dropped and a counter is surfaced in the UI.
- **Storage**: in-memory ring buffer (default last 200 sessions, configurable). Nothing is persisted.
- **Analysis** runs on the consumer side of the channel, off the request path.

### Analyzers (Core)

`IFindingAnalyzer` takes a completed session and returns findings.

- **N+1**: same *normalized* SQL (literals/parameters stripped) executed >= N times
  (default 5) in one session.
- **Duplicate query**: identical SQL *and* parameter values executed more than once in a session.
- **Slow query**: duration above a threshold (default 200 ms).
- **Too many queries**: total commands per request above a threshold.

SQL normalization is a small, well-tested component (`SqlNormalizer`) since both N+1 and
grouping depend on it.

## 4. Dashboard transport and UI

- The AspNetCore package maps a route group (default `/_peek`):
  - `GET /_peek` — the UI (embedded static files).
  - `GET /_peek/api/sessions` and `/_peek/api/sessions/{id}` — JSON.
  - `GET /_peek/api/stream` — Server-Sent Events with new/updated sessions.
  - `POST /_peek/api/clear` — clears the store.
- The UI is **embedded static HTML/CSS/JS**, no Node toolchain and no Blazor dependency, so it
  works in any host (Minimal APIs, MVC, Razor Pages, Blazor apps) without extra service
  registration conflicts. Prefer a tiny dependency-free approach (vanilla JS or Preact via
  vendored file).
- Peek's own routes and static files are excluded from capture.

## 5. Public API surface

```csharp
// Program.cs
builder.Services.AddPeek(options =>
{
    options.MaxSessions = 200;
    options.SlowQueryThreshold = TimeSpan.FromMilliseconds(200);
    options.RoutePrefix = "/_peek";
});

builder.Services.AddDbContext<AppDbContext>((sp, o) =>
    o.UseSqlServer(cs).AddPeek(sp));   // from Xibalbalabs.Peek.EntityFrameworkCore

app.UsePeek();                         // must be early in the pipeline
```

Rules: `AddPeek`/`UsePeek` are no-ops unless `IHostEnvironment.IsDevelopment()` (overridable
with an explicit, loudly named option such as `AllowOutsideDevelopment`).

## 6. Security and privacy defaults

- Active only in Development; dashboard accepts only loopback connections by default.
- Header redaction: `Authorization`, `Cookie`, `Set-Cookie`, `X-Api-Key` and a configurable list.
- Body capture is **off by default**; when on, size-capped and JSON fields matching
  `password|secret|token|key` are masked.
- SQL parameter values for parameters whose name matches the same patterns are masked.
- No telemetry, no network calls out of the process.

## 7. Architectural decisions (ADR summary)

| # | Decision | Alternatives considered | Rationale |
|---|---|---|---|
| 1 | In-process capture, in-memory store | OTLP receiver + external storage | Zero config; the main differentiator vs Aspire/Seq |
| 2 | Embedded static UI + SSE | Blazor Server, Blazor WASM, React build | No host coupling, no Node build, simple to ship in a NuGet |
| 3 | Bounded `Channel` between capture and store | Direct synchronous writes | Never slow down or break the app being debugged |
| 4 | `AsyncLocal` session scope + `Activity` | `IHttpContextAccessor` only | Works for background work started inside a request and for non-HTTP code |
| 5 | Separate EF Core package | Everything in one package | Avoid forcing EF Core dependencies on users who do not use it |
| 6 | Multi-target `net8.0;net10.0` | Latest only | Reach teams still on LTS .NET 8 |
| 7 | Central package management, `.slnx` | Per-project versions, `.sln` | Consistency, easier upgrades |

## 8. Quality and tooling

- xUnit + FluentAssertions-style assertions (or Shouldly) for tests; `WebApplicationFactory`
  for integration tests; SQLite in-memory for EF tests.
- Analyzers: `Microsoft.CodeAnalysis.NetAnalyzers`, nullable enabled, warnings as errors.
- CI: GitHub Actions — build, test, pack on every PR; publish to NuGet on tag.
- Versioning: MinVer or Nerdbank.GitVersioning (SemVer from git tags).
- License: MIT (decide and confirm with Simpat's open source policy before first release).
