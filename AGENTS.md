# Local Fork Coordinator Guide

## Purpose

This workspace coordinates the local OpenCode and OpenChamber forks for coupled API work. The normal task changes an OpenCode contract or server API, regenerates the local SDK, adapts OpenChamber, and validates a packaged Candidate app in Sandboxie.

## Repositories

- OpenCode: `D:\OpenChamber\opencode`
- OpenChamber: `D:\OpenChamber\openchamber`
- Coordination scripts: `D:\OpenChamber\coordinator`
- Official Codex source for reference: `D:\Codex`

Treat the repositories as separate edit and validation boundaries. Before editing either repository, read its root `AGENTS.md`, then read every required nearest package README, `DOCUMENTATION.md`, and project skill. Apply changes to each repository only during its explicit phase.

When implementing features or reviewing code, limit the scope to runtime, build, and packaging paths that OpenChamber actually uses. Verify those paths from concrete imports, export mappings, aliases, and packaging behavior; do not modify or review parallel implementations that OpenChamber does not consume.

Do not run git or GitHub commands unless the user explicitly requests them. Never commit, rebase, push, promote a Candidate, or rewrite a branch as an implicit follow-up.

Commit messages for commits made in the OpenCode and OpenChamber repositories must begin with `Local: `. Prepend this local-fork prefix to the format required by the target repository; for OpenCode, use `Local: type(scope): summary` (scope optional). This composition explicitly governs the upstream commit-format requirement for local-fork commits.

## Runtime Model

OpenChamber supports only this project's OpenCode fork as its backend. This applies both to the bundled service and to any CLI selected to run the backend. Upstream OpenCode is a migration reference, not a supported backend; do not maintain fallback behavior for it.

- Stable is the release package installed normally by the user. The coordinator does not launch, copy, hash, validate, or promote it.
- Candidate is `packages\electron\dist\win-unpacked\OpenChamber.exe` (or `win-arm64-unpacked` on ARM64) built from the local checkout.
- `scripts\Start-OpenChamberCandidate.ps1` starts Candidate in the configured Sandboxie box, normally `OpenChamberCandidate`. Candidate must never power the conversation that is repairing it.

Sandboxie supplies Candidate's default write isolation through its copy-on-write sandbox. The sandbox directory is intentionally host-visible for inspection and disposal; it is not a virtual machine. A user may explicitly configure Sandboxie resource rules or filesystem links to share selected data. Treat that as deliberate sharing, not as the default runtime model.

Before inspecting or cleaning Candidate's sandbox files, verify the configured box's `FileRootPath` in `C:\Windows\Sandboxie.ini` (`[OpenChamberCandidate]` for the normal box). Sandboxie owns the file-root location; do not assume `C:\Sandbox` or encode the root in coordinator scripts. The launcher's box name comes from `local-fork.config.psd1`.

Do not add custom runtime-root variables or paths. Existing OpenCode and OpenChamber data-directory overrides remain normal product behavior. In particular, do not clear `OPENCODE_CONFIG*` or `OPENCHAMBER_DATA_DIR`: an explicit user setting expresses an intent to control or share that location.

## Default Coupled Workflow

1. Use the normally installed release package for Stable work and conduct the development conversation from it, rooted at `D:\OpenChamber\coordinator`.
2. Read both repository instruction trees and inspect the actual API implementation before planning changes.
3. Modify the OpenCode contract/server implementation under the OpenCode repository rules.
4. Regenerate the current OpenCode client contract and build its client/schema/protocol package graph.
5. Link the generated local `@opencode/client`, `@opencode/schema`, and `@opencode/protocol` graph into every OpenChamber consumer with `scripts\Sync-OpenCodeSdk.ps1`.
6. Modify OpenChamber against that local SDK and run focused checks in both repositories. A local CLI with the official SDK is not a valid coupled-API test.
7. Run `dotnet .\scripts\ForkCoordinator.cs -- candidate-build`. It stages the fork's local Node service and native assets in the unpacked Candidate app.
8. Run `scripts\Start-OpenChamberCandidate.ps1`, validate Candidate in Sandboxie, then report the result. There is no promotion step.

## Migration Review

Document fork-only behavior in the local fork and cover it with local tests. When an upstream contributor rule asks for a companion edit or PR in an external repository (such as the official model-tools guide), do not change it to describe fork behavior. External publication is separate work and requires an explicit request.

For migration work, you may dispatch at most one Astra subagent with the `xhigh` variant for a final review, only after the entire migration, including required validation, is complete. This permission does not authorize implementation delegation or intermediate reviews; all other subagent restrictions remain unchanged.

## Upstream Upgrade Checks

Run tests and static checks (including `check:changed`) after the migration is complete, rather than after each commit.

After each OpenChamber upstream upgrade, read `scripts.package` in `D:\OpenChamber\openchamber\packages\electron\package.json` and `scripts.type-check` in `D:\OpenChamber\openchamber\package.json`, including the implementations they invoke. Compare their stages and dependencies with `BuildApplication` in `scripts/ForkCoordinator.cs`: the coordinator bypasses these aggregate entrypoints to schedule work in parallel. Account for every added, removed, or reordered build/check step and update the coordinator's scheduling where needed before considering the upgrade complete. A successful local build alone does not establish that all upstream steps ran.

## SDK Contract

OpenChamber consumes `@opencode/client` and `@opencode/schema`; the local SDK graph also includes the client's `@opencode/protocol` dependency. Public OpenCode API changes require:

- `bun run --cwd D:\OpenChamber\opencode\packages\client generate`
- `bun run --cwd D:\OpenChamber\opencode\packages\schema build`
- `bun run --cwd D:\OpenChamber\opencode\packages\protocol build`
- `bun run --cwd D:\OpenChamber\opencode\packages\client build`

All three SDK package versions must match OpenChamber's pinned root `@opencode/client` version and its schema/bundled server pins. Local links must cover the OpenChamber root and the `packages/ui`, `packages/web`, and `packages/vscode` workspaces, including the staged packages' internal dependency resolution. Do not edit generated SDK output by hand.

Use each package's build script to produce fresh `dist` output. SDK manifest transformation lives in the C# file-based app `scripts/Stage-OpenCodeSdk.cs`; preserve peer dependency metadata and resolve workspace/catalog versions rather than installing source packages into consumers.

SDK linking is all-or-restore: publish-shaped client/schema/protocol packages with `dist` exports are staged under `D:\OpenChamber\coordinator\generated\opencode-sdk\packages`. Install the staged workspace's dependencies at its final path so junctions do not refer to a renamed temporary directory. Each installed consumer SDK path is replaced with an NTFS junction; failure before all consumers resolve locally removes owned links and triggers one root frozen-lockfile reinstall. Never link SDK source packages directly because consumers would compile their TypeScript under incompatible tsconfigs. Never run `bun link` independently inside a workspace package. Type-check failure after complete junction installation intentionally leaves the local SDK active so OpenChamber can be adapted against the new contract.

## Candidate Build

Candidate and installable-package builds bundle OpenCode's dev-channel Node service from `D:\OpenChamber\opencode` into `resources\opencode-server`. The GUI-subsystem Electron host runs `serve.mjs` in Node mode with redirected handles. Windows process bindings match the target architecture; the independent NativeAOT broker stays x64 on x64 and ARM64. Core owns the Recycle Bin DLL and Util owns the broker. On Windows the OpenChamber service owns the `serve --stdio` pipe and stops its managed OpenCode on EOF. Other platforms use upstream signal-based shutdown and recovery where available. Terminals resolve the user's CLI from PATH.

Before any Electron packaging build, the coordinator uses `vswhere` to discover a complete Visual Studio 2022 instance with `Microsoft.VisualStudio.Component.VC.Tools.x86.x64`, then runs its Developer Shell by installation path for the target architecture. Do not hard-code an installation directory or instance ID.

## Release Contract

Installable packaging is a separate clean-source boundary owned by `scripts\ForkCoordinator.cs`. It requires clean `local` and `dev` worktrees, boots the packaged service against a temporary dev database, checks the fork API and EOF shutdown, validates updater metadata, and stages artifacts under `D:\OpenChamber\release`. `release.json` retains each installer artifact's SHA-256; `bundledOpenCodeTreeXxh128` is the lowercase hexadecimal XXH3-128 checksum (seed 0) of every file under `opencode-server`, computed in-process. Its input is `openchamber-service-tree-v1\0`, then files sorted by ordinal slash-separated relative path: little-endian 32-bit UTF-8 name length, name, little-endian 64-bit content length, contents. Packaging never uploads or installs a package.

Use PowerShell Core 7 through `pwsh`. Scripts and manually edited text files on this machine use CRLF line endings.
