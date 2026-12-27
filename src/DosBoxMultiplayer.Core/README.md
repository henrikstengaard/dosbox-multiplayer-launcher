# Core storage contract

`DataStore(root, launcherDirectory)` uses `launcherDirectory/settings.xml` and
`launcherDirectory/profiles/<record-guid>.xml`. Its `Games` library resolves
game folder names under `launcherDirectory/games`, never against the current
working directory.
The XML roots are `LauncherSettings` and `GameProfile`, with required
`schemaVersion="1"`; command arrays contain `Command` elements as in the
top-level README. Missing settings return defaults; malformed or invalid
existing files raise `InvalidDataException`. When the launcher settings file is
absent, an existing `root/settings.xml` is imported once. I/O errors are propagated.

`SaveProfile` assigns a GUID when `RecordId` is empty and updates the record
with that GUID otherwise. Multiple records may share a game `Id`.
`ReadTemplate(path)` parses and validates a template without saving it,
allows a blank installation directory, and returns it with no record ID.
Review its untrusted commands, set a game folder name, and call
`SaveProfile` to persist it. `ImportTemplate(path)` validates and immediately
saves a new record with a fresh GUID, returning it; it requires an installation
directory and never replaces an existing record.

`Validation.ValidateSettings` and `Validation.ValidateProfile` return void
and throw `ArgumentException` on invalid values (`ArgumentNullException`
for a null object). Profile modes may have empty command arrays; callers
must reject a launch mode with no commands. Settings paths are checked for
absolute, printable ASCII syntax and quotes, but are not tested for existence.
Profile installation directories must be a single printable ASCII folder
name without Windows-invalid characters or trailing dots/spaces;
callers must check the executable, configuration and game directory before
launching. This allows profiles to be managed while media is disconnected.
Only IPX is supported. Ports must be distinct and in 1024–65535.

`ScanGames()` adds and saves one profile per direct game folder not already
referenced by a profile (case-insensitive), returning the number added.
It validates all guesses before writing, never updates existing records,
and propagates filesystem errors. Empty folders still receive profiles.
Executable discovery is sorted, case-insensitive by extension, recursive,
and excludes linked directories/files and names unsafe for DOS commands.
Main guesses favor the folder name, then play/start/run/game; setup guesses
favor setup/config utilities. Only recognizable host/server and join/client
executables populate multiplayer modes; users must review game-specific
arguments. `ExecutableCommands` includes a directory change for a nested
executable. Linked game-library roots and installations are rejected.

`GetDataDirectory(true)` selects `data` beside the executable; false selects
the current user's LocalApplicationData directory. Saving creates directories
as needed and reports write failures without falling back to another location.
Writes stage a UTF-8 XML file in the destination directory and replace an
existing file only after serialization and flushing succeed.
