# LAN discovery

This standalone .NET Framework 4.0 / C# 4 x86 library implements README protocol v1. Build `DosBoxMultiplayer.Network.csproj` with MSBuild and the .NET Framework 4.0 targeting pack, using `Debug|x86` or `Release|x86`. Project GUID: `{73E92D5C-6A77-4A69-A998-31A07E5C32F4}`.

## Public API

Namespace `DosBoxMultiplayer.Network`:

- `sealed class SessionInfo`: read/write `Guid SessionId`, `string GameId`, `GameVersion`, `HostName`, `RoomName`, `Protocol`; `int Port`; `IPAddress Address`.
- `sealed class DiscoveryService : IDisposable`: `DiscoveryService(int discoveryPort, string adapterAddress)`; `event EventHandler SessionsChanged`; `void Start()`, `Stop()`, `Refresh()`, `StartAdvertising(SessionInfo)`, `StopAdvertising()`, `Dispose()`; `List<SessionInfo> GetSessions()`.
- Additional diagnostics: `event EventHandler<DiscoveryErrorEventArgs> Error`; `DiscoveryErrorEventArgs.Exception` is the underlying exception.

Pass null or an empty adapter address for automatic selection, or an active non-loopback local IPv4 address to select one adapter. Call `Start` before advertising or refreshing. Start, stop and stop advertising are idempotent. `Start` reports adapter and bind failures synchronously; `StartAdvertising` reports initial send failures synchronously. Subsequent send and receiver failures, and best-effort goodbye failures, are reported via `Error`. Subscribe before starting. After a fatal receive error, stop and restart the service. Dispose performs best-effort goodbye without raising errors. Events run on background threads or the calling thread, not a UI synchronization context; marshal them to the UI. Event-handler exceptions are isolated. Snapshots and advertised metadata are copied; mutating them does not alter service state. Stop clears the cache. Dispose waits for in-flight callbacks and prevents later callbacks.

Each announce requires a nonempty host name; host, optional version and optional room labels must be safe and at most 80 UTF-16 code units. The game ID is 1–64 lowercase ASCII letters, digits or hyphens; the protocol must be `Ipx`, the GUID nonempty and the game port 1024 through 65535 and distinct from the discovery port. The caller must supply a freshly generated random session GUID. Address is ignored when advertising; receiving uses the UDP source address. Unknown optional XML elements are ignored; duplicate known fields, DTDs, invalid UTF-8, and packets over 1200 bytes are rejected. Session identity is `(GUID, source IPv4)` and the cache is limited to 128 entries. Discovery is unauthenticated and never executes remote data; use only on a trusted LAN.

## Limitations

Directed broadcast uses currently active, non-loopback IPv4 addresses with masks; no limited-broadcast fallback, IPv6 or discover request is sent. `Refresh` reevaluates adapters and expiry; interface changes are not otherwise monitored. Adapter enumeration and broadcasts may fail due to OS, interface or firewall restrictions. Only one launcher should bind a discovery port per machine. UDP packets may be lost, reordered or spoofed; expiry is the fallback. Broadcasts do not traverse routers/VLANs by default. Windows XP and real multi-machine LAN behavior still require validation.

## Tests

The standalone test runner is kept here to honor the component-only directory constraint. Build `Tests/DiscoveryTests.csproj` using `msbuild Tests\DiscoveryTests.csproj /p:Configuration=Debug /p:Platform=x86`, then run `Tests\bin\x86\Debug\DiscoveryTests.exe`. The default protocol tests require no adapter or network. Pass `--network` for opt-in integration tests; these require an active non-loopback IPv4 adapter and UDP socket permission, take about 10 seconds, and report a blocked broadcast separately. The runner compiles the component sources directly so it can exercise internal parsing without adding a public API or third-party test dependency.
