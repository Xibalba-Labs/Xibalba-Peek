# Xibalba Peek — MVP Backlog

Sizes: **S** ≈ ½ day, **M** ≈ 1–2 days, **L** ≈ 3–5 days. Estimates are for one developer.
Release target: **v0.1.0** (all "Must" items). "Should" items may slip to v0.2.

## Milestone 0 — Repository foundation

| ID | Story | Size | Priority |
|---|---|---|---|
| F-1 | Create solution (`.slnx`), `src/` and `tests/` projects with the `Xibalbalabs.Peek.*` names, `Directory.Build.props`, central package management, `global.json`, `.editorconfig`. | M | Must |
| F-2 | GitHub Actions CI: restore, build, test on Windows + Linux for each target framework. | S | Must |
| F-3 | README skeleton, LICENSE, CONTRIBUTING, CODE_OF_CONDUCT, issue/PR templates. | S | Must |
| F-4 | Versioning (MinVer/NBGV) and NuGet pack settings (metadata, icon, README in package, SourceLink, deterministic builds). | S | Must |

**Done when:** `dotnet build` and `dotnet test` pass in CI on an empty but wired solution.

## Epic 1 — Core model and pipeline (`Peek.Core`)

| ID | Story | Size | Priority |
|---|---|---|---|
| C-1 | Event model: `PeekSession`, `RequestEvent`, `SqlCommandEvent`, `ExceptionEvent`, `Finding`. | S | Must |
| C-2 | `PeekScope` (AsyncLocal) to create/read the current session. | S | Must |
| C-3 | `IPeekSink` backed by a bounded `Channel`, drop counter, background consumer (`BackgroundService`). | M | Must |
| C-4 | `SessionStore`: thread-safe ring buffer with configurable size, query by id, clear. | M | Must |
| C-5 | `IPeekBroadcaster` that fans out session updates to subscribers (for SSE). | S | Must |
| C-6 | `PeekOptions` with validation and sensible defaults. | S | Must |
| C-7 | `Redactor` for headers, JSON fields and parameter names. | M | Must |

**Acceptance:** events written concurrently from many threads are never lost under capacity,
and never block the writer when the channel is full (covered by tests).

## Epic 2 — ASP.NET Core integration (`Peek.AspNetCore`)

| ID | Story | Size | Priority |
|---|---|---|---|
| A-1 | `AddPeek()` / `UsePeek()` extension methods; no-op outside Development; loopback-only guard. | M | Must |
| A-2 | Request capture middleware: method, path, query, status, duration, redacted headers, route template, endpoint name. | M | Must |
| A-3 | Exception capture (middleware try/catch + `IExceptionHandlerFeature`), stack trace parser separating app vs framework frames, exception fingerprint for grouping. | L | Must |
| A-4 | Exclude Peek's own routes and static assets from capture. | S | Must |
| A-5 | Optional request/response body capture (off by default, size cap, masking). | M | Should |
| A-6 | Minimal JSON API: list sessions, get session, clear. | M | Must |
| A-7 | SSE endpoint streaming new and updated sessions, with reconnect support (`Last-Event-ID`). | M | Must |

## Epic 3 — EF Core integration (`Peek.EntityFrameworkCore`)

| ID | Story | Size | Priority |
|---|---|---|---|
| E-1 | `DbCommandInterceptor` capturing commands, parameters, duration, rows, failures (sync + async). | M | Must |
| E-2 | `DbContextOptionsBuilder.AddPeek(IServiceProvider)` extension. | S | Must |
| E-3 | SQL formatting for display (keywords, line breaks) and "copy with parameters substituted" text. | M | Must |
| E-4 | Capture DbContext type and operation kind (query/save/transaction). | S | Should |
| E-5 | Mask values of sensitive-named parameters. | S | Must |

## Epic 4 — Analysis (`Peek.Core`)

| ID | Story | Size | Priority |
|---|---|---|---|
| N-1 | `SqlNormalizer` (strip literals/params, collapse whitespace/IN lists) with a thorough test suite. | M | Must |
| N-2 | N+1 analyzer (threshold configurable). | M | Must |
| N-3 | Duplicate-query analyzer. | S | Must |
| N-4 | Slow-query analyzer and "too many queries per request" analyzer. | S | Must |
| N-5 | Findings attached to sessions and exposed through the API. | S | Must |

**Acceptance (N-2):** the sample app's intentional N+1 endpoint produces a finding naming the
repeated query and the number of executions; a well-written endpoint produces none.

## Epic 5 — Dashboard UI (`Peek.Dashboard`)

| ID | Story | Size | Priority |
|---|---|---|---|
| U-1 | Embedded static asset pipeline served by `UsePeek()` (no Node build). | M | Must |
| U-2 | Layout, navigation, dark/light theme following the OS. | M | Must |
| U-3 | Live requests list (SSE): method, path, status badge, duration, query count, findings badge; filter by text/status. | L | Must |
| U-4 | Session detail: request info, timeline of SQL + exception events, findings panel. | L | Must |
| U-5 | SQL view: formatted text, parameters, duration, copy buttons (raw / substituted). | M | Must |
| U-6 | Exceptions view: grouped by fingerprint, app frames highlighted, link to originating request. | M | Must |
| U-7 | Clear, pause/resume stream, connection-status indicator. | S | Should |
| U-8 | Keyboard shortcuts and empty-state/onboarding hints. | S | Should |

## Epic 6 — Samples, tests and documentation

| ID | Story | Size | Priority |
|---|---|---|---|
| T-1 | Sample Web API (SQLite) with: healthy endpoint, intentional N+1, slow query, thrown exception. | M | Must |
| T-2 | Integration tests with `WebApplicationFactory`: capture, correlation, redaction, Development-only gating, loopback guard. | L | Must |
| T-3 | EF interceptor tests against SQLite in-memory. | M | Must |
| T-4 | Overhead benchmark (BenchmarkDotNet) comparing request latency with and without Peek. | M | Should |
| D-1 | README with 30-second quick start, GIF/screenshots, feature list, configuration table. | M | Must |
| D-2 | Docs: configuration, security model, how analyzers work, troubleshooting. | M | Should |
| D-3 | First release: tag `v0.1.0`, publish to NuGet, GitHub release notes. | S | Must |

## Suggested sprint plan

| Sprint | Scope | Outcome |
|---|---|---|
| 1 | F-1..F-4, C-1..C-7 | Solution builds in CI; capture pipeline tested |
| 2 | A-1..A-4, A-6, A-7, E-1, E-2, T-1 | Requests and SQL flow end-to-end into the API |
| 3 | A-3, E-3, E-5, N-1..N-5, U-1..U-3 | Findings produced; live request list in the browser |
| 4 | U-4..U-6, T-2, T-3, D-1, D-3 | Full dashboard; **v0.1.0 released** |

## Post-MVP ideas (not committed)

Outgoing `HttpClient` capture, `ILogger` correlation, Dapper/ADO.NET support, OTLP export,
export/share a session as a file, persistent sessions option, query plan hints, MCP server
exposing captured sessions to AI tools.

## Open questions

1. License: MIT vs Apache-2.0, and Simpat approval to publish.
2. Final target frameworks (`net8.0;net10.0`?).
3. UI approach spike: vanilla JS vs Preact (decide at U-1, timebox one day).
4. Which databases to verify beyond SQLite (SQL Server, PostgreSQL) before v0.1.0.
