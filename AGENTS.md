# AGENTS.md — DouPard (斗豹划词)

Guidance for AI agents working in this repository.

## Repository overview

DouPard is a selection pop-quick translation & AI assistant app (macOS + Windows). The repo holds three platform implementations:

- `Sources/` — macOS Swift (AppKit + SwiftUI), built via `scripts/build.sh` (`swiftc`, arm64-apple-macos14.0)
- `windows-dotnet/` — Windows .NET 9 (WPF), built via `dotnet build src/DouPard/DouPard.csproj -c Release`
- `windows/` — Windows Go (MyGo Direct3D 11) build, cross-compiled

This repo is a **fork** of `AceCandy/DouPard`: `origin` is the owner's fork `zxzvsdcj/DouPard` (writable, all issue/label ops target it), `upstream` is the parent repo. All gh issue/label operations pass `-R zxzvsdcj/DouPard` explicitly.

## Agent skills

### Issue tracker

Issues and specs live as GitHub issues in `zxzvsdcj/DouPard`, operated with the `gh` CLI and always passing `-R zxzvsdcj/DouPard`. See `docs/agents/issue-tracker.md`.

### Triage labels

Five canonical roles: `needs-triage`, `needs-info`, `ready-for-agent`, `ready-for-human`, `wontfix`. See `docs/agents/triage-labels.md`.

### Domain docs

single-context. See `docs/agents/domain.md`.