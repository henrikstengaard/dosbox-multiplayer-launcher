# Compatibility status

The solution targets the .NET Framework 4.0 full profile, x86 and C# 4.0. It uses standard Windows Forms and does not include DOSBox, a .NET runtime, or game files.

The build workflow uses MSBuild on `windows-2022` and the build-time-only `Microsoft.NETFramework.ReferenceAssemblies.net40` package pinned to 1.0.3. The application has not yet been validated on Windows XP SP3, Windows 10/11, or against DOSBox 0.74-3. Successful compilation and automated tests do not establish XP compatibility.

All shipped game profiles are unverified starting points. Test the actual game edition and configure its own multiplayer setup on two isolated LAN machines before treating a profile as supported. XP and the unauthenticated discovery protocol belong only on a trusted isolated network.
