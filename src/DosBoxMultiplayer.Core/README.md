# Core storage contract

`DataStore(root)` uses `settings.xml` and `profiles/<record-guid>.xml`.
The XML roots are `LauncherSettings` and `GameProfile`, with required
`schemaVersion="1"`; command arrays contain `Command` elements as in the
top-level README. Missing settings return defaults; malformed or invalid
existing files raise `InvalidDataException`. I/O errors are propagated.

`SaveProfile` assigns a GUID when `RecordId` is empty and updates the record
with that GUID otherwise. Multiple records may share a game `Id`.
`ReadTemplate(path)` parses and validates a template without saving it,
allows a blank installation directory, and returns it with no record ID.
Review its untrusted commands, set a local installation directory, and call
`SaveProfile` to persist it. `ImportTemplate(path)` validates and immediately
saves a new record with a fresh GUID, returning it; it requires an installation
directory and never replaces an existing record.

`Validation.ValidateSettings` and `Validation.ValidateProfile` return void
and throw `ArgumentException` on invalid values (`ArgumentNullException`
for a null object). Profile modes may have empty command arrays; callers
must reject a launch mode with no commands. Paths are checked for absolute,
printable ASCII syntax and quotes, but are not tested for existence. On
Windows, the installation directory must use an absolute local drive path;
callers must check the executable, configuration and game directory before
launching. This allows profiles to be managed while media is disconnected.
Only IPX is supported. Ports must be distinct and in 1024–65535.

`GetDataDirectory(true)` selects `data` beside the executable; false selects
the current user's LocalApplicationData directory. Saving creates directories
as needed and reports write failures without falling back to another location.
Writes stage a UTF-8 XML file in the destination directory and replace an
existing file only after serialization and flushing succeed.
