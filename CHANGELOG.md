# Changelog

All notable changes to this project are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/) and the project adheres to
[Semantic Versioning](https://semver.org/).

## [0.1.0] - Unreleased

First MVP.

### Added
- `AddPeek()` / `UsePeek()` for ASP.NET Core, active only in Development, localhost only.
- Request capture with sensitive header redaction.
- EF Core command capture (`AddPeek(sp)` on `DbContextOptionsBuilder`) with parameter masking,
  formatted SQL and "copy with parameters" text.
- Exception capture with parsed stack frames, application-vs-framework frame classification,
  grouping fingerprint and inner exceptions.
- Analyzers: N+1, duplicate query, slow query and too many queries per request.
- Live dashboard: requests list, session detail with SQL timeline, and grouped exceptions.
- JSON API and Server-Sent Events stream under the configurable route prefix.
- Validated `PeekOptions`.
- Sample API demonstrating a healthy endpoint, an N+1, a slow query and an exception.
