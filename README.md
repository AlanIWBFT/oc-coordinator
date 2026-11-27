# Local OpenChamber and OpenCode Fork Workflow

This directory coordinates coupled local-fork API development without modifying either repository's machine-specific configuration.

## Prerequisites

Use PowerShell Core 7 or newer through `pwsh`, not Windows PowerShell 5.1 through `powershell.exe`, and a .NET SDK supporting C# file-based apps for SDK staging and coordinator commands. Windows packaging requires a complete Visual Studio 2022 instance with the VC++ x64/x86 tools and Windows SDK. The coordinator discovers it through `vswhere` and initializes its Developer Shell by the discovered installation path before native Electron modules rebuild.

Candidate isolation requires Sandboxie-Plus. The default launcher is `C:\Program Files\Sandboxie-Plus\Start.exe` and the default box is `OpenChamberCandidate`; both are configurable in `local-fork.config.psd1`.

## Layout

- `D:\OpenChamber\openchamber`: local OpenChamber fork.
- `D:\OpenChamber\opencode`: local OpenCode fork and source build input.
- `D:\OpenChamber\bun-v1.4.5-release\bun.exe`: verified official Bun 1.4.5 runtime used by Windows Candidate and release builds.
- `D:\OpenChamber\openchamber\packages\electron\dist\win-unpacked`: x64 Candidate app built from the local checkout.
- `D:\OpenChamber\openchamber\packages\electron\dist\win-arm64-unpacked`: ARM64 Candidate app built from the local checkout.
- `D:\OpenChamber\release`: atomically prepared Windows release directories.
- `D:\OpenChamber\coordinator\generated\opencode-sdk`: generated workspace containing publish-shaped local client/schema/protocol packages used by junction consumers.

The installed release package is Stable. It is an ordinary user installation, not a coordinator-managed slot. The coordinator has no Stable, Rescue, external CLI copy, runtime-root tree, manifest, or promotion command.

## Candidate Isolation

### Linux x86-64 Candidate

Linux builds use Bun 1.4.5 or a later 1.4.x release, Node.js 22 or newer, PowerShell Core 7, rsync, and a .NET SDK supporting C# file-based apps for SDK staging.

```powershell
pwsh -NoProfile -File scripts/Build-LinuxCandidate.ps1
```

The script synchronizes the current OpenCode and OpenChamber sources, including uncommitted edits, into `~/.local/state/openchamber-fork/build`. It excludes Windows dependencies and build output, installs Linux dependencies from the frozen lockfiles, regenerates the client contract, and links the publish-shaped client/schema/protocol graph into all four consumers using symbolic links. It bundles the dev-channel Node service from the local OpenCode source, packages with `--publish=never`, and verifies the final AppImage and native modules. It does not run git, upload, install, or launch the application. Use `-PrepareOnly` to stop after source synchronization and dependency installation. `-SourceRoot` and `-BuildRoot` select different source and managed build directories.

Artifacts are under `~/.local/state/openchamber-fork/build/openchamber/packages/electron/dist`, including `OpenChamber-<version>-linux-x86_64.AppImage`. The Windows source directories retain their own dependencies and artifacts. Linux uses the existing ordinary process-spawn and non-Windows filesystem paths; the Windows Process Broker and Recycle Bin helper are not ported.

Linux runtime validation uses a desktop-compatible, directory-scoped CoW view. It preserves original paths and reads the host's existing files, redirecting writes in the protected directories into disposable layers. Environment-variable data relocation and special synchronization of global AGENTS, skills, or credentials are not needed. This is a development environment for trusted local forks, not a hostile-application sandbox.

Start the built AppImage inside CoW:

```powershell
pwsh -NoProfile -File scripts/Start-LinuxCandidate.ps1
```

For a timed startup check, use `-SmokeSeconds 30`. This requests termination after 30 seconds and allows another 10 seconds before force termination. It is a smoke run, not an assertion that every application feature is ready. `-BuildRoot` selects the managed Linux build directory. The launcher requires a systemd user session, a local Wayland or X11 display, and bash, zsh, or sh as the login shell. It rebuilds the environment from `systemctl --user show-environment --output=json` and runs the login shell inside CoW instead of inheriting the development agent's private service URLs, passwords, and CLI overrides. User settings in the login environment and shell configuration remain effective.

The launcher uses one `fuse-overlayfs` mount per protected directory, with bubblewrap arranging the view. `/` and the system program/library directories no longer pass through FUSE. The default protected roots are HOME, `/tmp`, `/var/tmp`, and existing `/mnt`, `/media`, and `/run/media` directories. Standard application data locations and absolute data-directory overrides are resolved, including symlinks, and overlapping roots are collapsed. A missing configured directory is protected through its nearest existing ancestor without creating it on the host. The managed build directory and launch working directory are included by the Candidate launcher.

For projects, common Git directories, or data locations outside those roots, add an absolute directory:

```powershell
pwsh -NoProfile -File scripts/Start-LinuxCandidate.ps1 -CowPath /data/projects
```

Multiple directories can be passed from PowerShell with `-CowPath @('/data/projects', '/srv/git')`. The remaining ordinary filesystem view is read-only: a missed data directory must not silently become a host write. Do not place application data under the directly shared `XDG_RUNTIME_DIR`. If a login-shell configuration introduces a data path not covered by the initial layout, the entrypoint reports it before application startup; add that directory with `-CowPath` rather than relocating the data through environment variables.

Copied ownership is represented by user xattrs; no host root privileges or recursive ownership changes are required. Each mount root receives the source directory's ownership and mode before mounting, preserving HOME permissions and `/tmp`'s sticky writable mode. Install `fuse-overlayfs`, `bubblewrap`, util-linux (`setpriv`, `mountpoint`), coreutils (`realpath`, `stat`), and `attr` (`setfattr`) before use; `fusermount3` comes from FUSE. Desktop lifecycle uses systemd's `systemd-run` and `systemctl`. `xdg-dbus-proxy` is no longer used.

Desktop mode shares the host PID, IPC, network, and hostname view. A unique systemd user scope handles remaining child processes on exit; a session lock prevents overlapping Candidate launches. Keeping host PID identity is important: Electron passes its PID to desktop services such as systemd. Candidate's AppImage is extracted inside CoW with extraction output suppressed, then AppRun starts normally. There is no tray proxy, PID handshake, or stdin startup gate. Normal exit is available from the tray menu's **Close** item, even when closing the window only hides it. Non-desktop filesystem tests retain a private PID namespace for cleanup.

Each invocation starts fresh layers under `~/.local/state/openchamber-fork/cow/<run>/` (override the parent with `-SandboxRoot`). `layout.json` records the actual source roots, shared interface paths, and lifecycle scope, without environment values or credentials. Numbered directories contain `upper/` (retained changes), `work/` (internal metadata), and `merged/` (mounted only while running). The storage directory is hidden from the application's view. Keep the upper layers private: they can contain copied credentials and application data. Do not edit or delete a run while mounted. After normal exit, confirm each `Merged` path listed in `layout.json` is no longer a mountpoint before removing that run. Layers are not automatically reused or merged back into the host; older run directories retain their original layout.

CoW boundaries and current limitations:

- Desktop mode directly shares `/run/user/<uid>`, `/dev/shm`, X11 sockets when present, `/dev/dri`, NVIDIA device nodes, and `/dev/snd`. Existing SSH/GPG agent sockets and an absolute Wayland socket outside the runtime directory are also passed through. This covers the standard display, graphics, audio, input-method and authentication interfaces without per-application permission patches. These are shared services/devices, not CoW storage.
- Session D-Bus is direct, without filtering or rewriting the address. Root-visible runtime sockets, including the system bus, remain subject to normal host OS permissions rather than a custom allowlist. Portals, notifications, keyrings and systemd can therefore work normally, but host services may modify host files or launch processes outside CoW. Merely making the filesystem mount read-only does not make socket requests read-only.
- Networking is shared, including localhost and abstract Unix sockets. Remote API calls, scheduled tasks, clipboard/compositor actions, authentication-service updates, and kernel-generated crash reports are not rolled back. External editors/file managers can see the host version of a path rather than its CoW version. Direct local writes in the listed CoW roots are isolated; host-mediated side effects are not.
- The lower filesystem is live, not a point-in-time snapshot. Files already copied into the upper layer stop following host changes. Concurrently changing multi-file databases are not guaranteed a transactionally consistent snapshot.
- The bundled service uses channel `dev` and normally uses `opencode-dev.db`; an official stable CLI normally uses `opencode.db`. CoW does not rename or synchronize these databases. An empty Fork session list can therefore be expected even when the managed CLI starts successfully. To seed the Fork database, explicitly back up the stable database with SQLite after closing the applications; the launcher never does this automatically.
- Chromium's three transient `Singleton*` entries are removed only in the CoW profile view so Candidate does not reuse the host application's single-instance lock. No global settings, skills, or authentication files are specially synchronized.

To discard retained CoW runs after closing Candidate (Stable can remain open):

```powershell
pwsh -NoProfile -File scripts/Clear-LinuxCow.ps1 -WhatIf
pwsh -NoProfile -File scripts/Clear-LinuxCow.ps1
```

Use `-SandboxRoot` if a custom storage directory was used. Cleanup keeps the storage parent, validates run directory names, and refuses unexpected entries, active mounts, or an occupied desktop Candidate lock. It never stops applications or forces unmounts.

Run the filesystem regression checks without launching Electron:

```powershell
pwsh -NoProfile -File scripts/Test-LinuxCow.ps1
```

Run the visible Candidate tray integration check:

```powershell
pwsh -NoProfile -File scripts/Test-LinuxCandidateTray.ps1
```

It identifies only the native tray connection belonging to its own launcher's descendant, exercises Hide Window, Show Window, and Close through the actual exported tray menu, and verifies normal exit, deregistration, scope cleanup, and unmounting. The timed fallback is only failure cleanup, not a substitute for a passing tray exit.

The checks exercise tmpfs, the home filesystem, and the source filesystem: original reads, root-directory creation, copy-up writes, deletion, rename, symlink writes, child writes, detached-child cleanup, host permissions, retained upper files, fresh-layer behavior, unmounting, and exit-code propagation. They also check that an ordinary socket in CoW is isolated while a host runtime socket remains directly usable. Add `-Desktop` to `Test-LinuxCow.ps1` to verify shared runtime writes and systemd-scope cleanup. The visible AppImage tray lifecycle is tested separately. Full input-method, audio, remote SSH and in-app upgrade testing remain separate checks.

Follow-up: the early server dependency preload is a Windows-specific startup-speed optimization. It can be disabled on Linux in a later change. The initial Linux build retains the preload and its environment-access audit, but preloads only the SDK client entrypoint to avoid importing the SDK process-launch dependencies before the shell environment is ready.

### Windows Candidate

Candidate starts from the unpacked Electron executable inside the configured Sandboxie box. Sandboxie redirects its writes to a copy-on-write sandbox, which keeps default Candidate state separate from the installed Stable application. The sandbox files remain visible to the host by design so they can be inspected or removed between tests. This is not a virtual machine or a security boundary against the host user.

On this machine, `OpenChamberCandidate` uses `D:\OpenChamber\CandidateSandbox` as its file root. Sandboxie owns this setting: the authoritative value is `FileRootPath` in the `[OpenChamberCandidate]` section of `C:\Windows\Sandboxie.ini`. Verify the current value before locating isolated logs, databases, or files, or cleaning sandbox data; do not assume a default `C:\Sandbox` path. The directory may not exist before Sandboxie first creates data there. The launcher selects the box by name from `local-fork.config.psd1`, so moving its file root requires no launcher path change.

Sandboxie resource rules and filesystem links may be configured manually to share selected host paths. That is an explicit user choice. OpenCode's ordinary `OPENCODE_CONFIG*` variables and OpenChamber's `OPENCHAMBER_DATA_DIR` remain supported product overrides and are intentionally inherited rather than scrubbed by the launcher.

## Manual Upstream Rebase

Upstream rebases are decision-heavy maintenance and are always performed manually. No coordinator script fetches or rebases either repository. Select the OpenChamber target tag first and derive the OpenCode target from its exact client/schema and bundled server pins. Then migrate each repository in its explicit phase, rebasing onto the selected tags.

Run `scripts\Get-UpstreamRebaseContext.ps1` to inspect local branches, worktree states, the OpenChamber target branch, the pinned SDK version, and the expected OpenCode release tag. The command is read-only and never fetches missing refs.

When replaying older patches:

- OpenChamber publishes the running desktop port separately from the saved port preference. Skip the older conditional write to `desktopLocalPort` (`2a55c117b5`).
- OpenChamber v2.8.1 resolves the request directory for tool output by session ID and writes the response to the displayed store. Keep the cross-directory regression test from `ebbe7be692`; the hook itself is upstream.
- OpenCode v2.4.2 already tries the system ripgrep first. The remaining part of `6affabe46f` passes the thread count from `RIPGREP_CONFIG_PATH` to local searches while keeping upstream's `--no-config` for other options.

## Coupled Development

1. Use the normally installed release package as Stable. Do not start the development conversation from Candidate.
2. Make the OpenCode API change, regenerate the client contract, and build the local client/schema/protocol SDK packages.
3. Run `scripts\Sync-OpenCodeSdk.ps1` to stage and junction-link the local SDK into every OpenChamber consumer.
4. Adapt OpenChamber and run focused source checks.
5. Run `dotnet .\scripts\ForkCoordinator.cs -- candidate-build`.
6. Run `scripts\Start-OpenChamberCandidate.ps1`.
7. Validate the packaged Candidate inside Sandboxie. Discard or inspect its Sandboxie data as needed; do not promote it.

`candidate-build` regenerates and links the SDK, packages the fork's dev-channel service under `resources/opencode-server`, and produces an unpacked application with `--dir --publish=never`. The coordinator verifies the Electron version, the service's fork commit and native assets, then uses the packaged Electron Node runtime to check the fork API, isolated `opencode-dev.db`, and shutdown on stdin EOF. The launcher uses Sandboxie's `/wait` mode and returns after Candidate exits.

Windows `candidate-build` and `release-build` use `D:\OpenChamber\bun-v1.4.5-release\bun.exe` and verify its version before starting the build. The coordinator sets `PATH`, `BUN`, `npm_execpath`, and `OPENCHAMBER_OPENCODE_BUN_RUNTIME` so SDK generation, packaging, and service bundling use that Bun executable. The packaged service runs on Electron's Node runtime.

### Windows installer migration checks

Installer QA uses dedicated Sandboxie boxes, not the normal Candidate box. Give them write-only views of the application's HKCU/HKLM install registrations, Run entries, Electron profile, OpenChamber data, and OpenCode data/cache so the fixtures cannot read the host's existing installation state. Resolve the box's file root from Sandboxie configuration before inspecting its files. Do not share these test paths with the host.

Build `scripts/Test-WindowsInstallMigration.cs` with `dotnet build scripts/Test-WindowsInstallMigration.cs -o generated/windows-migration-probe`. Install the original per-user package inside the box with `/D=%LOCALAPPDATA%\Programs\OpenChamberMigrationBaseline`, then run the probe there with `seed enabled` or `seed disabled`. `assert enabled` and `assert disabled` verify migration, the startup command or its absence, unchanged data markers, and journal cleanup. The disabled fixture represents turning startup off in OpenChamber, which removes its Run entry; Windows StartupApproved state is outside the migration contract. These fixture operations refuse to run outside Sandboxie. `interrupt <pid>` stops only a generated test installer after the per-user registration is removed and a source-path journal exists; rerun the installer and assert again. The host-side `cdp` and `tokens` modes inspect the test page and real process elevation without screenshots.

Create test installers from the current unpacked Candidate through Electron's `package.mjs --win --x64 --prepackaged <unpacked-directory> --config.directories.output=<coordinator-generated-test-directory> --publish=never`, after initializing the same Visual Studio environment as ordinary packaging. These are QA artifacts, not clean-source release packages. Test ordinary installation, disabled startup, interruption/retry, repeated installation, and packaged startup. Sandboxie virtualizes filesystem access and can alter elevation/unelevated-shell handoff behavior; genuine UAC cancellation, host Program Files ACLs, and installer-triggered non-elevated restart remain separate native Windows acceptance checks.

Electron's `build:web-assets` owns the sequence of building OpenChamber's own `packages/sdk`, building Web, and staging the Web assets through a temporary directory. The packaged backend resolves `@openchamber/sdk` through its `dist` exports, so dependency installation or the separate OpenCode SDK build cannot substitute for refreshing this package after source updates. The coordinator invokes this upstream sequence once instead of maintaining a separate SDK prebuild.

### Parallel Windows builds

Both coordinator commands finish OpenCode SDK linking before starting independent branches for Web assets (including the OpenChamber SDK build), the local OpenCode service and its staged verification, target-architecture ripgrep preparation, Electron main, native modules, and one root `type-check`. Root checking runs `bun check -b` plus Electron's syntax checks; it uses source mappings rather than UI declaration output. The main bundler leaves the backend external, so it does not race the Web branch's SDK output. Ripgrep is staged by Electron's `prepare:ripgrep` script under `resources/ripgrep`, independently of the bundled service. Electron main includes the preload-environment audit, and native rebuilding includes the Windows shell module. Release also runs lint alongside those branches. Packaging starts only after every branch succeeds.

`Build.Processes.cs` assigns each branch to a Windows Job Object at process creation. The first failure stops new commands, terminates the other branch jobs, and waits for their descendants to exit. Ctrl+C uses the same cancellation path. Successful branches also drain leftover compiler processes. The coordinator then cleans native header staging and releases its optional drive mapping. A per-checkout mutex prevents Candidate and release builds from writing the same output concurrently.

Run the process ownership regression checks after compiling the test app:

```powershell
dotnet build scripts/Test-BuildProcesses.cs
dotnet run --file scripts/Test-BuildProcesses.cs --no-build
```

The checks use short-lived fixture processes. They cover concurrent execution, argument and environment forwarding, failure cancellation, descendant cleanup, launch errors, and competing builds. They do not build or launch OpenChamber.

`scripts\Sync-OpenCodeSdk.ps1` regenerates the OpenCode client, then builds `@opencode/client`, `@opencode/schema`, and `@opencode/protocol`. On Windows, `Build-OpenCodeSdk.cs` runs the three builds concurrently with job-based failure cancellation. Each package reads workspace source exports and writes its own `dist`. `Stage-OpenCodeSdk.cs` creates publish-shaped manifests with `dist` exports, concrete dependency versions, and preserved peer metadata. The packages live under `generated\opencode-sdk\packages`; dependencies are installed at this final location so workspace junctions do not point into a renamed temporary directory. All four consumers and the staged packages' internal resolution paths must resolve to this local graph, with one Node invocation per resolution origin. A partial staging or junction failure removes owned links and performs one root frozen-lockfile reinstall. After linking, one root `type-check` runs unless `-SkipTypeCheck` was requested. Type-check failures leave the local SDK active for adaptation. `scripts\Restore-OfficialOpenCodeSdk.ps1` removes owned links and restores dependencies from the frozen lockfile.

## Release Packaging

Installable packaging is separate from Candidate testing. It requires clean OpenChamber `local` and OpenCode `dev` worktrees and a matching SDK version. Run:

```powershell
dotnet .\scripts\ForkCoordinator.cs -- release-build
```

The builder regenerates and links the SDK, runs the root type-check and lint, bundles OpenCode from local source with channel `dev` and the Windows GUI PE subsystem, packages with `--publish=never`, verifies the packaged CLI subsystem and `opencode-dev.db` default path, validates `latest.yml`, and atomically writes the installer, blockmap, update manifest, and `release.json` under `D:\OpenChamber\release`. It never uploads or installs a package. Install the validated package normally to update Stable.

## Windows GitHub Release

GitHub Draft creation is a separate, explicit step after `release-build`. The dedicated script targets `AlanIWBFT/openchamber`, mirrors the title and release notes from the matching `openchamber/openchamber` release, and uses Markdig source spans to strip literal `@` markers from ordinary Markdown text that can contain GitHub user or team mentions. Markdig-recognized code, explicit Markdown links, and angle-bracket CommonMark autolinks are left untouched; common embedded forms such as email addresses and `git@github.com` are preserved; and the original Markdown is edited in place rather than rendered again. Release notes containing an `@` marker in a raw HTML block, in any Markdown paragraph that also contains inline raw HTML, in mathematics, in an HTML entity, or in a bare `scheme://` or standalone `www.` URL fail before Draft creation instead of being guessed at. The script uploads only the installer, blockmap, and architecture-appropriate Windows updater manifest from one immutable local release directory. `release.json` is used to revalidate the local files but is not uploaded.

Create or resume the Draft:

```powershell
dotnet .\scripts\Publish-OpenChamberRelease.cs -- D:\OpenChamber\release\OpenChamber-1.19.0-win-x64
```

Run the focused release-note sanitizer regression suite:

```powershell
dotnet .\scripts\Test-ReleaseNotesSanitizer.cs
```

Relative release-directory arguments are resolved from the current working directory, not from the coordinator directory.

Before changing GitHub, the script validates the local release and requires `gh` to be authenticated as `AlanIWBFT`, the target repository to remain public, and the exact OpenChamber source commit recorded in `release.json` to already exist in `AlanIWBFT/openchamber`. It never pushes source. It creates or resumes a matching Draft, pins the Draft target to that exact commit, rejects extra or mismatched assets, and verifies GitHub's uploaded SHA-256 digests. A failed upload intentionally leaves the validated Draft resumable by the same command. The script never publishes the Draft or changes Latest; review and publish it manually on GitHub, which creates the release tag if it does not already exist.
