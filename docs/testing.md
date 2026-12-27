# Testing

Run `scripts\build.cmd` from a Windows developer command prompt with MSBuild and the .NET 4.0 targeting pack installed. It builds Release/x86 and runs the dependency-free profile, configuration, and discovery protocol tests. Set `Configuration=Debug` to build and test Debug instead.

For an optional local UDP socket test, run `src\DosBoxMultiplayer.Network\Tests\bin\x86\Release\DiscoveryTests.exe --network`. It requires an active non-loopback IPv4 adapter. Broadcast delivery and multiplayer still need two separate machines or VMs.

Before a release, validate the extracted ZIP on Windows XP SP3 x86 and a current Windows x64 machine with .NET 4.0 and DOSBox installed separately. Test host, discovery, manual join, goodbye, expiry, blocked discovery, paths with spaces, and game-specific multiplayer setup using legally obtained local copies of at least two games. Record OS, emulator, game editions, commands, and outcomes; do not claim compatibility based on CI alone.
