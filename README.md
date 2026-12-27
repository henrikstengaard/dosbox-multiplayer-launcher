# DOSBox Multiplayer Launcher

**Project specification and local development guide**

Status: first implementation; Windows XP, real DOSBox sessions and game templates require manual validation

Target milestone: v1.0 — Windows XP-compatible LAN multiplayer launcher

## Getting started

1. Install .NET Framework 4.0 and DOSBox 0.74-3 separately, and extract the release ZIP to a writable folder.
2. Run `DosBoxMultiplayer.exe`. Put a portable DOSBox installation in `dosbox` beside the launcher, including `dosbox.exe`, or use **Settings** to select a separately installed executable. If the `dosbox` folder exists, it takes precedence and must contain `dosbox.exe`. Optionally select a base configuration. The launcher's generated configuration replaces the base file's `[autoexec]`; move any commands you need into the game profile.
3. Install each game in its own folder under `games` beside the launcher, then choose **Games > Scan games folder**. The scan adds profiles only for folders without one, guessing the main executable and recognizable setup/host/client utilities. It defaults the version to `1.0` without detecting the installed version. Edit each profile to review the guesses; empty or unrecognized folders may need commands entered manually. The dropdown beside each command type lists `.exe`, `.com`, and `.bat` files, including files in subfolders, and appends the selected executable (with a directory change when needed). Existing commands and arguments remain editable.
4. Alternatively, add a profile or import an example from `templates`. Enter only the game's folder name (for example, `Duke3D`), not an absolute path. Templates are unverified starting points; their version labels are defaults, not automatically detected from game files. Profiles also accept custom DOSBox options as INI sections and `key=value` lines; the launcher reserves `[ipx]` and `[autoexec]`. Check the installed edition and review all imported commands before use.
5. Select a local profile and choose **Single-player**, **Setup**, **Host**, or **Join**. The host name defaults to your current username and can be edited. Join uses the selected LAN session, or opens manual join if none is selected. Only the host can use **Stop session**. For a LAN session, the host and client must also use the game's own multiplayer setup.

To display a game image, place a PNG you have permission to use in the `screenshots` folder beside the launcher, named after the profile ID (for example, `screenshots/carmageddon.png`). No game screenshots are bundled.

The host and clients must use the same discovery UDP port and compatible game versions. Open the selected discovery and IPX UDP ports on the trusted LAN only. An advertised session does not establish that IPX or the game is ready. Manual join can work when broadcast is blocked. Do not expose this unauthenticated service or an XP machine to the Internet.

Settings live in `settings.xml` beside the executable, profiles in `profiles`, and games in `games`. These locations must be writable. Move the launcher, settings, profiles, games and optional `dosbox` folder together to retain their relative locations. If no settings file exists beside the launcher, settings from the previous data directory are imported automatically. Logs and temporary run data normally live in `%LOCALAPPDATA%\DosBoxMultiplayerLauncher`; pass `--portable` to put these in `data` beside the executable instead. DOSBox, the .NET runtime, and game files are not included.

To migrate an older installation, copy its GUID-named profile XML files from the old data directory into `profiles`, move each game's files into `games/<folder>`, and change each XML `InstallDirectory` to just `<folder>`. Absolute installation paths are no longer accepted. Keep existing edited profiles when updating; bundled examples are now in `templates` to avoid mixing templates with active profiles. Scanning never overwrites an existing profile, matches folder names case-insensitively, and does not infer game-specific multiplayer arguments. Linked game directories are not supported.

## Build and release

On Windows, install MSBuild and the .NET Framework 4.0 targeting pack, then run `scripts\build.cmd` and `scripts\package.cmd`. The build script runs the dependency-free test executable; the package is `dist\DosBoxMultiplayer-win-x86.zip`. When the targeting pack is unavailable, install the build-time-only `Microsoft.NETFramework.ReferenceAssemblies.net40` NuGet package version `1.0.3` and set `FrameworkRoot` to its `build` directory before building. The release workflow does this on `windows-2022`, builds and tests each push/PR, uploads the ZIP, and creates a GitHub Release for tags beginning with `v`. CI success is not a substitute for XP and two-machine game testing.

See [compatibility](docs/compatibility.md) and [testing](docs/testing.md) for validation status and manual checks. The project owner has not yet selected a license. The ZIP contains no third-party games or DOSBox binaries.

## 1. Purpose

Build a small, standalone C# application that makes it easy to host and join multiplayer DOS games running in DOSBox. Players on the same local network should be able to discover a hosted session automatically, select it, and launch the game with the appropriate DOSBox networking configuration. No account, external service, or Internet connection should be required.

The application is intended for retro-computing enthusiasts using real Windows XP machines as well as newer Windows PCs. It is a launcher, not a DOS emulator, an IPX implementation, a game server or a game redistribution package.

### Core user stories

- As a player, I can select an installed DOS game and start it in single-player mode.
- As a host, I can start a network session with one click and advertise it to other launchers on my LAN.
- As a client, I can see available sessions without knowing the host's address, select one, and start my local copy of the game.
- As a player, I can join by entering an IPv4 address and port manually if automatic discovery is unavailable.
- As a user, I can configure my own DOSBox executable, game installation, game launch commands and settings without modifying source code.
- As a developer, I can extend game profiles and networking modes without changing the user interface for each game.

## 2. Non-negotiable compatibility requirements

| Item | Requirement |
| --- | --- |
| Minimum operating system | Windows XP SP3, 32-bit |
| Additional target | Windows 10 and Windows 11 (x64 running the x86 application) |
| Runtime | .NET Framework 4.0 (not .NET Core, .NET 5+, or .NET Framework 4.5+) |
| Language baseline | C# 4.0 |
| UI | Windows Forms (WinForms), standard controls |
| Build target | x86, .NET Framework full profile v4.0 |
| Primary emulator | Classic DOSBox 0.74-3, subject to testing on XP |
| Connectivity | IPv4 on a local network; UDP for discovery and IPX tunnelling |
| Storage | UTF-8 XML; no database required |
| Runtime dependencies | Framework class libraries only, apart from the separately installed DOSBox |
| Distribution | Portable ZIP containing the launcher and sample profiles; .NET Framework and DOSBox installed separately |

Windows XP SP3 supports the .NET Framework 4.0 family (4.0.3 is the final supported update). Target the base 4.0 reference assemblies rather than depending on 4.0.3-specific APIs. XP is no longer supported or patched; deployment must be intended for a trusted, isolated LAN. Do not expose XP, the launcher discovery service or the IPX server directly to the Internet.

Avoid APIs introduced after .NET Framework 4.0, async/await, modern JSON libraries, WPF/Avalonia, WebView2, TLS-dependent services, native dependencies requiring newer Windows, and newer operating-system APIs. Use `Thread`, `BackgroundWorker`, `System.Threading.Timer`, `UdpClient`, `Socket`, `Process`, `XmlSerializer`, and other APIs in the 4.0 reference assemblies. Marshal UI updates using `Control.BeginInvoke`.

Use a standard user account; the launcher must not require administrator privileges. If Windows Firewall prompts for access, instruct the user to permit the required traffic on their trusted LAN only. Do not silently disable the firewall or attempt automatic router port forwarding.

## 3. Scope and priorities

### v1.0 (MVP)

- Windows Forms main window with local game profiles and available LAN sessions.
- CRUD operations for game profiles and application settings.
- Single-player launch, IPX host, IPX client (discovered and manual).
- Local UDP discovery, session expiry and graceful stop.
- Generate a disposable DOSBox configuration per launch and start the configured DOSBox executable.
- Detect missing paths, invalid configuration, conflicting launcher state, process failures and unsupported profile modes; display actionable errors.
- Keep local application data and logs; no telemetry.
- Documentation and portable release package.

### Explicitly out of scope for v1.0

- Native Windows or physical DOS IPX networking, game emulation, game binary modification or game file transfer.
- Internet matchmaking, NAT traversal, relay servers, UPnP and public server directories.
- Chat, synchronized ready/start lobby, password-protected rooms, actual in-game player counts and automatic game-state detection.
- Serial/null-modem and other protocols until separately implemented and tested.
- Bundling original game executables, ROMs, copyrighted artwork or commercial game data.

## 4. User interface

Use a resizable classic desktop layout suitable for 800x600 and 1024x768 screens. Use system fonts, keyboard navigation, visible focus, native dialog boxes, and a status bar. Avoid a hardcoded XP theme so the program uses the OS appearance.

```text
+---------------------------------------------------------------------+
| DOSBox Multiplayer Launcher                                        |
| File   Games   Network   Settings   Help                           |
+--------------------------------+------------------------------------+
| Installed games                | Selected game details              |
| Doom II                        | Title / profile / local path      |
| Duke Nukem 3D                  | Game and networking options       |
| Warcraft II                    | [Single-player] [Host game...]     |
| [Add] [Edit] [Remove]           | [Join...] [Stop session]          |
+--------------------------------+------------------------------------+
| Available LAN sessions                                               |
| Game                Host         Address           Port    Status   |
| Duke Nukem 3D       RETRO-PC1    192.168.1.105     21300   Available |
| [Refresh]                    [Join by IP...] [Join selected]       |
+---------------------------------------------------------------------+
| LAN ready | 1 session found                                         |
+---------------------------------------------------------------------+
```

Dialogs:

- **Settings:** DOSBox executable, optional base configuration, discovery port, default IPX port, network adapter selection (automatic by default), log location.
- **Edit game:** ID, title, version label, installation folder, DOS launch commands for each mode, optional setup command and profile-level settings.
- **Host game:** selected profile, port, editable host name (defaulting to the current username), optional room title and reachable LAN addresses. Warn if another active session exists.
- **Join by IP:** local profile, literal IPv4 address or locally resolvable host name, UDP port.
- **Join discovered session:** select a matching local profile; show version mismatch warning and require confirmation where appropriate. If missing, allow adding or selecting a local profile. Never download or execute data supplied by the remote host.

`Available` in the session list means that the host launcher is advertising and its DOSBox process was started; it does not prove that the game is accepting players or that IPX is reachable. Do not show guessed player counts.

## 5. Proposed repository structure

```text
dosbox-multiplayer-launcher/
  DosBoxMultiplayer.sln
  README.md
  LICENSE                         # choose before distributing
  ROADMAP.md
  .gitignore
  .gitattributes
  docs/
    architecture.md
    discovery-protocol.md
    compatibility.md
    testing.md
  src/
    DosBoxMultiplayer.Core/        # models, validation, settings, profiles
    DosBoxMultiplayer.Network/     # UDP discovery and session tracking
    DosBoxMultiplayer.DosBox/      # configuration generation/process lifecycle
    DosBoxMultiplayer.WinForms/    # views, presenters, application composition
  tests/
    DosBoxMultiplayer.Tests/       # dependency-free console test runner
    fixtures/                     # synthetic config files and packet fixtures
  templates/                      # example profile templates
    blood.xml
    command-and-conquer.xml
    descent.xml
    descent-2.xml
    doom.xml
    doom2.xml
    duke3d.xml
    heretic.xml
    hexen.xml
    red-alert.xml
    rise-of-the-triad.xml
    shadow-warrior.xml
    warcraft2.xml
  scripts/
    build.cmd
    package.cmd
```

The tree is the original proposed structure; the implementation currently uses the projects and scripts described above, with component documentation alongside the source. Projects use legacy/non-SDK-style `.csproj` files with explicit references and source items, `TargetFrameworkVersion=v4.0` and `PlatformTarget=x86`. Do not retarget to a newer framework just because the development machine supports it.

### Dependency direction

```text
WinForms --> Core
WinForms --> Network --> Core
WinForms --> DosBox  --> Core
Tests    --> Core, Network, DosBox
```

No network/launcher logic in Windows Forms event handlers beyond calling application services. Core must not depend on WinForms, discovery, or the DOSBox executable. External processes and network listeners should be replaceable by small interfaces in tests.

| Component | Responsibility |
| --- | --- |
| `GameProfile` | Stable ID, local title/path, optional version, mode commands and overrides |
| `LauncherSettings` | Emulator paths, ports, network preferences |
| `IGameProfileRepository` | Load, validate, save, update and remove XML profiles |
| `ISettingsRepository` | Load and persist user settings |
| `DiscoveryMessage` / `SessionInfo` | Versioned wire message and local tracked session |
| `IDiscoveryService` | Start/stop listener and advertisement, refresh, session events |
| `SessionRegistry` | Deduplicate sessions, record receipt time, expire entries |
| `IDosBoxConfigBuilder` | Build and validate an effective launch configuration |
| `IDosBoxProcessRunner` | Start, monitor, stop and dispose owned processes |
| `LaunchCoordinator` | Coordinate host/client/single-player state transitions and cleanup |
| `MainForm` / presenter | Render profiles/sessions, handle commands and report errors |

## 6. Persistence and game profiles

Store settings in `settings.xml`, active profiles in `profiles` and installed games in `games` beside the executable, independently of the working directory or `--portable` flag. Store logs and temporary run data under `%LOCALAPPDATA%\DosBoxMultiplayerLauncher\`, or in `data` beside the executable with `--portable`. If a required location is not writable, report an error rather than writing to an unexpected folder.

Load shipped examples from `templates` on demand into the active profile folder. Do not overwrite edited profiles when updating the application. Do not commit machine-specific settings, active profiles or commercial game assets to Git.

### Example game profile XML

This is a proposed schema and illustrates the distinction between local installation details and shared identity. The exact multiplayer commands must be checked against the installed game's version and documentation; launching `DUKE3D.EXE` alone does not establish an in-game multiplayer match.

```xml
<?xml version="1.0" encoding="utf-8"?>
<GameProfile schemaVersion="1">
  <Id>duke-nukem-3d</Id>
  <Title>Duke Nukem 3D</Title>
  <GameVersion>Atomic 1.5</GameVersion>
  <InstallDirectory>Duke3D</InstallDirectory>
  <Protocol>Ipx</Protocol>
  <SinglePlayerCommands>
    <Command>DUKE3D.EXE</Command>
  </SinglePlayerCommands>
  <HostCommands>
    <Command>SETUP.EXE</Command>
  </HostCommands>
  <ClientCommands>
    <Command>SETUP.EXE</Command>
  </ClientCommands>
  <SetupCommands>
    <Command>SETUP.EXE</Command>
  </SetupCommands>
</GameProfile>
```

- `Id` is a stable shared identifier (lowercase ASCII letters, digits and hyphens, 1–64 chars). Multiple local versions may use the same game ID, but each local installation needs its own local record identity (e.g. a GUID filename).
- `InstallDirectory` is one directory name directly inside the launcher's `games` folder. Absolute paths, parent traversal, path separators and linked game directories are rejected.
- The version label is optional and user-managed; it is not proof of binary compatibility. Compare normalized version labels and warn when they differ or are unknown. Stronger file verification is later work.
- Launch commands are explicitly user-authored, local, trusted configuration. They may include command-line arguments and game-specific setup utilities. Treat imported profiles as untrusted until the user reviews them.
- Validate required fields, supported modes, paths and sizes; reject unexpected schema versions. Disable DTD processing and external XML entity resolution. Save by staging a temporary file in the same folder and replacing the previous valid version safely; do not silently discard settings on errors.
- Restrict generated mount paths to validated local directories, reject newline/control characters or embedded quotes, and check for unsupported characters in classic DOSBox configuration encoding. Start with ASCII-compatible paths/commands for XP and classic DOSBox; test non-ASCII paths before claiming support.
- A profile may optionally specify allowlisted per-game DOSBox overrides (CPU cycles, memory, sound, display). Do not advertise machine paths, executable names, launch commands, or configuration contents over the network.

## 7. LAN discovery protocol (version 1)

DOSBox IPX tunnelling and launcher discovery are independent. Discovery exchanges session metadata; actual game traffic travels through the emulator.

```text
Host launcher -- UDP broadcast advertisement (45200) --> Client launchers
Host DOSBox   <-- UDP IPX tunnel (21300 by default) --> Client DOSBox
```

### Transport

- IPv4 UDP port `45200`, configurable identically on all launchers.
- Use one receiver socket per application, bound to the chosen local port. Run one launcher per PC for the MVP; detect bind failure and show how to resolve it. Multi-instance loopback testing is handled separately.
- Enable broadcast on the sending socket; enumerate active IPv4 interfaces, exclude loopback by default and calculate the directed broadcast address from each IP/mask. Use the user's explicit adapter selection if provided. A limited broadcast (`255.255.255.255`) may be tested as a fallback; do not assume broadcasts cross subnets, VPNs or VLANs.
- Advertise every 2 seconds while a host session is active. Expire an entry 7 seconds after the last valid announcement; calculate expiry from local monotonic elapsed time (e.g. `Stopwatch`), not the peer's wall clock.
- On clean stop, broadcast a `goodbye` packet once or a small bounded number of times. Time-based expiry is the reliable fallback for crashes and packet loss.
- Refresh re-evaluates adapters and the cached session list; it may send an immediate `discover` request in a later revision, but v1 only requires periodic announcements (no request/reply amplification).
- Default IPX game port `21300` UDP. Validate `1024..65535`, distinct from the discovery port. The classic DOSBox default is 213 if an explicit port is omitted; always specify our chosen port on both host and client.
- No incoming TCP listener in v1.0. Manual direct join works even when discovery broadcast is blocked, if the IPX UDP traffic is reachable.

### Wire format

Use strict UTF-8 XML with a single datagram per message, a small maximum size (1200 bytes), protocol version, message type and a random session GUID. This avoids third-party JSON dependencies and supports .NET Framework 4.0 directly.

```xml
<DosBoxLan version="1" type="announce">
  <SessionId>09d12adb-12ec-4b2f-bff6-f66c7b1eea18</SessionId>
  <GameId>duke-nukem-3d</GameId>
  <GameVersion>Atomic 1.5</GameVersion>
  <HostName>RETRO-PC1</HostName>
  <RoomName>Friday LAN</RoomName>
  <Protocol>Ipx</Protocol>
  <Port>21300</Port>
</DosBoxLan>
```

A `goodbye` uses the same root, version and type `goodbye`, and only `SessionId` is required. XML is shown indented for documentation; compact serialization is recommended.

Receiver rules:

1. Reject oversized datagrams, malformed UTF-8/XML, DTDs/entities, unknown versions and types, invalid GUIDs, unsupported protocol values, invalid ports and excessive field lengths (including host, room and version labels, each max 80 chars). Use safe display strings and ignore unknown optional fields.
2. Take the host IP address from the received UDP packet's `RemoteEndPoint.Address`; never trust an embedded address or remote-supplied path. Require a usable unicast IPv4 address. Use the advertised IPX port rather than the discovery datagram's source port.
3. Key by `(SessionId, source IPv4)` so different interfaces can be tracked without confusing unrelated hosts. Optionally collapse identical session GUIDs into one UI row while retaining the actual reachable endpoint choices. A goodbye only removes that sender's entry. Ignore self-announcements for the current host session.
4. Bound the total number of tracked sessions (e.g. 128), and handle duplicates, out-of-order goodbye/announce packets, burst traffic and malformed packets without crashing the receiver/UI. Newly arriving stale announcements can briefly reappear; normal expiry removes them.
5. Update last-seen on valid announces, publish snapshots safely to the UI, and dispose the socket during shutdown to unblock a blocking receive. Use bounded thread joins; do not use `Thread.Abort`.

This discovery protocol is not authenticated. A local attacker could spoof advertisements or spoof the source of a goodbye. Do not auto-launch games based on beacons, and do not claim cryptographic peer identity or game compatibility. The user must choose to join; remote metadata must never be treated as commands. Restrict use to a trusted LAN.

## 8. DOSBox integration

The launcher uses DOSBox's built-in `IPXNET` utility, not a new IPX stack. Configure the `[ipx]` section, then issue the correct command in `[autoexec]`. The emulator does not expose a standard external API for verifying an in-game connection.

### Host example

```ini
[ipx]
ipx=true

[autoexec]
ipxnet startserver 21300
mount c "C:\Games\Duke3D"
c:
SETUP.EXE
```

### Client example

```ini
[ipx]
ipx=true

[autoexec]
ipxnet connect 192.168.1.105 21300
mount c "C:\Games\Duke3D"
c:
SETUP.EXE
```

### Single-player example

```ini
[ipx]
ipx=false

[autoexec]
mount c "C:\Games\Duke3D"
c:
DUKE3D.EXE
```

These are generated config fragments; the real config should retain the user's chosen display, audio and CPU settings. The examples start the game's setup utility for network play. Actual multiplayer configuration and startup depend on each game (including network mode, player count and episode choices). Verify these profiles experimentally before marking them fully supported.

### Configuration/building rules

1. Read a user-selected base DOSBox config, or use emulator defaults and minimal overrides if none is provided. Do not modify the original base file.
2. Parse INI sections case-insensitively and merge base and profile overrides predictably. Retain unrelated settings and comments where practical. Replace conflicting `[ipx]` values, and deliberately rebuild `[autoexec]` instead of appending to an existing autoexec section. Explain that custom base autoexec commands need migration into the local game profile; do not silently execute unknown base commands.
3. Write exactly one effective config to a per-launch temporary/run directory under application data, using a unique run GUID and DOSBox-compatible encoding/line endings. Avoid conflicting duplicate sections and values.
4. Validate resolved executable and mount paths and normalize/validate port and IPv4 values. Resolve manual hostnames locally using IPv4 before rendering the connect command. Do not interpolate raw discovery data into DOSBox commands.
5. Launch `dosbox.exe -conf "<absolute-generated-config-path>"` with `ProcessStartInfo.FileName` set to the executable path, a carefully quoted argument string, intentional working directory (typically DOSBox installation folder), and `UseShellExecute=false`. No `cmd.exe`, PowerShell script or shell expansion is needed. Support paths containing spaces. Test the effective command and settings with DOSBox 0.74-3.
6. Track the process started by this run only. Subscribe to `Exited` and handle short-lived process races. On exit, stop advertising if hosting, expire the local session, release handles and remove the temporary configuration (or retain a bounded diagnostics copy when enabled). Never terminate arbitrary `dosbox.exe` processes by name.
7. Optional automatic `exit` in game commands should be a local profile setting. Otherwise users may return to the DOSBox prompt. Stopping a session must explain whether it also ends the DOSBox process; prefer allowing graceful close with confirmation before force-terminating the owned process.

### Important distinction: IPX server vs. in-game host

Starting `IPXNET STARTSERVER` makes the emulator an IPX tunnel server. It does not automatically create a match inside the game. The host still needs to choose the game's own multiplayer/host option unless its profile supplies verified launch parameters. The client must likewise choose the game's join option where applicable. Some games require different commands for host and client, or additional configuration; support those as separate local profile fields.

## 9. Lifecycle and concurrency

For the MVP, permit at most one owned DOSBox run per launcher. Keep UI responsive and prevent double-click races.

```text
Idle -> StartingHost -> Hosting -> Stopping -> Idle
Idle -> StartingClient -> ClientRunning -> Stopping -> Idle
Idle -> StartingSinglePlayer -> SinglePlayerRunning -> Stopping -> Idle
                Any startup failure -> cleanup -> Idle + error
                Unexpected DOSBox exit -> cleanup -> Idle
```

Host steps:

1. Validate profile and config; choose/reserve a session ID and check local UDP port availability as a best-effort diagnostic (release any probe before DOSBox starts; a race is still possible).
2. Generate config and start DOSBox. Do not advertise if process start fails.
3. After successful process start and a short startup grace period, begin announcing while the process remains alive. Do not claim that a process health check guarantees IPX startup. Show `Available` state and tell the host to verify the DOSBox message / in-game readiness. Genuine automatic readiness verification is a later enhancement and must be based on evidence rather than a timer.
4. Stop advertising on user stop, process exit, or app shutdown; send goodbye best-effort. Return to Idle exactly once, including error paths.

Client steps:

1. Choose a discovered endpoint or type an address and port. Select a matching local game installation and confirm version mismatches.
2. Build the client config and start DOSBox. Do not claim a successful IPX handshake merely because the process exists. The user can check `IPXNET STATUS` inside DOSBox where supported, and the game's own connection feedback.
3. Show useful connection troubleshooting (host active, port, firewall, same game/version) and permit return to the main window when the emulator exits.

Use a synchronized coordinator state, one background receiver, one advertisement timer, UI thread marshaling, and explicit disposal. Make start/stop idempotent and avoid event callbacks after disposal.

## 10. Building locally

### Development workstation

- Use a supported modern development OS, ideally Windows 10/11, not XP as the primary development workstation.
- Visual Studio 2010 with the correct .NET Framework 4 targeting pack is a straightforward historically compatible project/toolchain baseline. Visual Studio 2019 or earlier may be used if the .NET Framework 4.0 reference assemblies and relevant MSBuild tooling are installed; verify on the actual machine.
- A newer compiler is acceptable only if using the genuine 4.0 reference assemblies, C# 4.0 language restrictions and x86 target; do not retarget to 4.8 merely to make a local build succeed. Any reference-assembly package used by modern tooling is build-time only and must be pinned. Record the verified build toolchain in `docs/compatibility.md`.
- Install DOSBox 0.74-3 separately and obtain legal copies of test games. Install .NET Framework 4.0 on the XP test machine from trusted offline media.

Example commands from a Visual Studio Developer Command Prompt, once the solution and scripts exist:

```bat
msbuild DosBoxMultiplayer.sln /t:Rebuild /p:Configuration=Debug /p:Platform=x86
msbuild DosBoxMultiplayer.sln /t:Rebuild /p:Configuration=Release /p:Platform=x86
```

Configure the solution's `Debug|x86` and `Release|x86` mappings explicitly. `scripts/build.cmd` should wrap the verified commands and fail on errors. `scripts/package.cmd` should stage the Release executable, project assemblies, license/README and clean sample profiles in `dist/`; it should not redistribute DOSBox or game binaries in v1. Record both runtime requirements, any build prerequisites and exact packaging steps in README.

## 11. Git workflow

The following is the original bootstrap example; the repository and initial implementation now exist.

```bash
mkdir dosbox-multiplayer-launcher
cd dosbox-multiplayer-launcher
git init
# Copy this document into PROJECT_SPEC.md first.
git add PROJECT_SPEC.md
git commit -m "docs: define XP-compatible DOSBox multiplayer launcher"
```

Use a main branch and short feature branches, with reviewable commits and tags for released versions. Work on one milestone at a time; update documentation when implementation contracts change.

Suggested initial commit sequence:

1. `build: scaffold net40 x86 solution and dependency-free test runner`
2. `feat: add game profiles and launcher settings`
3. `feat: generate DOSBox configuration and launch local games`
4. `feat: add versioned UDP LAN discovery and expiry`
5. `feat: add host and client workflows`
6. `feat: add Windows Forms session browser and profile editor`
7. `test: validate XP compatibility and multiplayer smoke tests`
8. `docs: document usage and publish portable v1.0.0`

Suggested `.gitignore` (adjust for the actual solution):

```gitignore
[Bb]in/
[Oo]bj/
.vs/
*.suo
*.user
*.userosscache
*.sln.docstates
TestResults/
packages/
dist/
data/
logs/
*.log
```

Use `.gitattributes` to normalize text and ensure Windows scripts use CRLF, e.g. `* text=auto`, `*.cmd text eol=crlf`, `*.bat text eol=crlf`. Keep build settings and profile templates in Git; keep personal paths, real game binaries, test VM disks, generated configurations and release executables out of Git. Add a repository remote only when the owner has chosen where to host the source. License remains an owner decision; MIT is a reasonable proposal for a small original launcher, not an already-granted license.

## 12. Testing strategy and release acceptance

Automated tests should target net40/x86, require no game files and be runnable via an ordinary console test executable returning nonzero on failure. Prefer deterministic fixtures and injectable clocks/process wrappers. Exercise networking end to end on two separate machines or VMs to avoid ambiguous shared UDP port behavior on Windows.

| Area | Test / acceptance criterion |
| --- | --- |
| Framework | All projects compile against .NET Framework 4.0, x86; no accidental higher-runtime dependencies |
| XP startup | Portable build opens on clean 32-bit XP SP3 with only required runtime and DOSBox installed; no administrator privileges required |
| Newer Windows | Same build opens and runs successfully on at least one Windows 10/11 x64 system |
| Profile round trip | Add/edit/remove; XML round trips; malformed XML fails clearly without losing previous valid data |
| Config generation | Single-player disables IPX; host uses STARTSERVER and selected port; client uses CONNECT and the resolved host/port; settings preserved; paths with spaces work |
| Process lifecycle | Missing executable and startup failure are handled; exiting DOSBox clears state; stop affects owned process only; no orphan listener/temp files |
| LAN discovery | Host appears on another PC within 5 seconds on a healthy same-subnet LAN; repeated beacons do not duplicate rows |
| Session removal | Graceful goodbye removes the relevant record; lost goodbye/crash expires within roughly 8 seconds of last announce |
| Malformed packets | Bad UTF-8/XML, oversized messages, unsupported versions, spoofed embedded address and malicious command strings do not crash or trigger process launch |
| Firewall and adapters | Clear guidance when UDP is blocked; manually connecting to valid host still works when just broadcast is blocked; test cable disconnect/reconnect and multi-adapter systems |
| Manual join | Valid IP/port accepted; invalid, newline-injected and out-of-range values rejected |
| Compatibility | Missing or mismatched local game profile is handled without attempting remote file execution or claiming compatibility |
| Actual multiplayer | On two XP or mixed XP/modern Windows machines, launch legal same-version copies of at least two IPX games and complete a real multiplayer match or session |
| UI usability | Operable at 800x600, keyboard navigation, responsive during network operations and DOSBox startup |
| Packaging | Extract ZIP to a writable folder with spaces and run without installers beyond required runtime/emulator |

### Game verification matrix

Initial candidates are Doom II, Duke Nukem 3D, Warcraft II, Descent and Blood. These are candidates, not verified support claims. For each tested edition record a profile ID, version, required local executables, host/client launch commands, setup steps, emulator version and result. Test at least two genuinely different game startup workflows before release. Do not publish a template as validated until the exact version has passed the test.

### Manual test environment

- XP SP3 32-bit VM or physical retro PC, preferably isolated from public Internet.
- Windows 10/11 64-bit machine using the same build.
- Virtual machines must share an appropriate isolated/bridged LAN segment for broadcast testing; NAT-only VM modes may block discovery. Do not lower network isolation beyond what is needed.
- Two local installations of the same DOS game version; test both XP host and XP client.
- Exercise game UDP port and discovery UDP port separately. Confirm with DOSBox output (`IPXNET STATUS` when available), firewall rules and actual in-game play. Capture only test network traffic if diagnosis is needed.

Do not label v1.0 as verified for XP until real XP runtime tests have passed. A successful modern build or test run alone does not establish XP compatibility.

## 13. Implementation roadmap

| Milestone | Deliverable / exit condition |
| --- | --- |
| M0 — Bootstrap | Solution, legacy project files, README/spec, build script, first clean net40/x86 compilation |
| M1 — Local launch | Profile persistence, config builder, process lifecycle, single-player manual smoke test |
| M2 — IPX | Host/client config and manual address join; real two-PC networking smoke test |
| M3 — Discovery | Protocol serializer/parser, broadcaster/receiver, registry, expiry, negative tests |
| M4 — UI | Working profile editor, settings, session list, host/join/stop flow, responsive UI |
| M5 — Release | XP + current Windows validation, two tested games, ZIP, compatibility notes, tag v1.0.0 |
| v1.1 | Ready lobby and synchronized launch (requires separate lobby protocol), optional game checksums, expanded verified profiles |
| v1.2 | Serial/null-modem backend after studying DOSBox command/config behavior, optional local chat |
| v1.3 | Optional separate dedicated IPX relay/server or Internet features on supported OS only, with distinct threat model and explicit approval |

Avoid implementing advanced features before the first full XP LAN test. Dedicated hosting, lobby and real-time game player counts are separate features, not guarantees derived from DOSBox's process state.

## 14. Decisions and open questions

The following are proposed defaults to allow development to begin without blocking:

- Use English in source code, project documentation and initial UI; localizations can be added later.
- Support IPX first; keep protocol mode behind a small adapter boundary for future serial networking.
- Use XML for both configuration and discovery to avoid runtime dependencies.
- Default discovery/IPX UDP ports are 45200/21300 respectively, user-configurable; ports are project defaults, not reserved public assignments.
- Support one active run per launcher and multiple independently advertised sessions across the LAN.
- Keep DOSBox as a user-supplied installation/executable and all game data local.

Decisions still requiring owner input: project name/namespace finalization, open-source license, eventual distribution and code signing, desired initial game versions, and whether later versions should support native DOS/Windows IPX interoperability. Also confirm the availability of a physical XP PC or test VM for acceptance testing.

## 15. Instructions for an AI-assisted coding session

Use this document as the implementation contract. Start with M0, then implement milestones in order. Before writing code, inspect the existing repository (if any), build files and prior commits rather than assuming an empty project. Preserve the .NET Framework 4.0/x86/XP constraint in every change. Prefer minimal dependencies, small reviewable components, documented public contracts and incremental tests. Never silently retarget to a newer runtime or substitute another UI framework. Do not declare a milestone complete unless its exit criteria are met; distinguish automated tests, modern Windows testing and actual XP validation. When implementation details differ from this proposal, document the reason and update the specification/protocol with the code. Keep untested claims explicit. If the local environment cannot build .NET Framework 4.0, state the blocker and provide reproducible build instructions instead of fabricating a successful build.

## 16. References

- Microsoft — .NET Framework on Windows, including legacy XP versions: https://learn.microsoft.com/en-us/dotnet/framework/install/on-windows-and-server
- Microsoft — .NET Framework versions and dependencies: https://learn.microsoft.com/en-us/dotnet/framework/install/versions-and-dependencies
- Microsoft — lifecycle FAQ, .NET Framework: https://learn.microsoft.com/en-us/lifecycle/faq/dotnet-framework
- DOSBox Wiki — IPX and serial networking (`IPXNET STARTSERVER`, `CONNECT`, etc.): https://www.dosbox.com/wiki/Connectivity
- DOSBox Wiki — IPX networking examples: https://www.dosbox.com/wiki/Networking_using_DOSBox_IPX
- DOSBox — official project and downloads: https://www.dosbox.com/

The launcher and discovery protocol are implemented, but the sample profiles, generated configuration, XP compatibility and real multiplayer workflows have not yet been verified on Windows XP.
