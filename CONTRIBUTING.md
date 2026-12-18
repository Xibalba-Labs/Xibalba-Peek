# Contributing to Xibalba Peek

Thanks for your interest! Contributions of all sizes are welcome.

## Getting started

1. Fork and clone the repository.
2. Install the .NET 10 SDK (and the .NET 8 runtime for multi-target tests).
3. `dotnet build Xibalbalabs.Peek.slnx && dotnet test Xibalbalabs.Peek.slnx`

## Workflow

- Open an issue first for anything beyond a small fix, so we can agree on the approach.
- Branch from `main`; keep pull requests focused and small.
- Add or update tests for behavior changes.
- Warnings are errors in `src/` and `tests/`; fix them rather than suppressing.
- Follow `.editorconfig` (file-scoped namespaces, usings outside the namespace).
- Public APIs need XML documentation.

## Commit and PR guidelines

- Use clear, imperative commit messages ("Add N+1 analyzer").
- Describe *what* and *why* in the PR and link the related issue or backlog item.

## Security

Peek captures request and SQL data. Never log secrets by default. Report vulnerabilities
privately through GitHub's "Report a vulnerability" (Security tab), not in public issues.
