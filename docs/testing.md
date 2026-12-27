# Testing

Run `scripts\build.cmd` from a Windows developer command prompt with MSBuild and the .NET 4.0 targeting pack installed. It builds Release/x86 and runs the dependency-free profile, configuration, and discovery protocol tests. Set `Configuration=Debug` to build and test Debug instead.

For portability and profile editing, extract the ZIP to a writable folder,
install two games under `games`, and choose **Games > Scan games folder**.
Review the guessed main/setup utilities, scan again to confirm no duplicates,
and verify edits survive another scan. Try a game without executables.
Check all four executable dropdowns with mixed-case `.exe`, `.com`, `.bat`
files and nested utilities; selections append commands without losing custom
arguments. Change the game folder field and reopen a dropdown to verify it
refreshes. Move the whole launcher folder, launch from a different working
directory, and confirm profiles load and DOSBox mounts the relocated game.
Repeat with and without `--portable`; only log/run storage should change.
Check that settings are saved beside the executable and legacy settings are
imported when the new file is absent. Test with `dosbox/dosbox.exe`, without
the `dosbox` directory (using the configured path), and with the directory
present but its executable missing. Verify the editable host name defaults to
the current username and appears to clients; check Join with and without a
selected session, and that Stop session is enabled only while hosting.
Confirm invalid folder paths and filesystem permission errors are
reported rather than silently ignored.

For an optional local UDP socket test, run `src\DosBoxMultiplayer.Network\Tests\bin\x86\Release\DiscoveryTests.exe --network`. It requires an active non-loopback IPv4 adapter. Broadcast delivery and multiplayer still need two separate machines or VMs.

Before a release, validate the extracted ZIP on Windows XP SP3 x86 and a current Windows x64 machine with .NET 4.0 and DOSBox installed separately. Test host, discovery, manual join, goodbye, expiry, blocked discovery, paths with spaces, and game-specific multiplayer setup using legally obtained local copies of at least two games. Record OS, emulator, game editions, commands, and outcomes; do not claim compatibility based on CI alone.
