# Build and test on Windows

You need Windows x64, PowerShell, .NET Framework 4.8, and an installed Steam copy of R.E.P.O. The script uses the .NET Framework C# compiler and reads Unity and Steamworks references from that installation.

```powershell
.\build.ps1 -GamePath 'D:\Steam\steamapps\common\REPO'
```

The script downloads pinned BepInEx and YamlDotNet archives and verifies their SHA-256 hashes. For an offline build, pass the original downloaded files with `-BepInExArchive` and `-YamlDotNetArchive`. Use `-OutputDirectory` to change the default `dist` folder. The standalone guest launcher and the optional expanded distribution ZIP are the release outputs.

## Verification

`tests/GuestSmoke.cs` exercises the bootstrap, package extraction, preferences, and simulated Steam handoff. It takes three local archives in order: the pinned Windows BepInEx release, Thunderstore BepInExPack 5.4.2100, and Thunderstore REPOLib 2.0.1. It uses dummy game files and child test processes.

```powershell
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $compiler /nologo /platform:x64 /codepage:65001 /reference:System.Net.Http.dll,System.IO.Compression.dll,System.IO.Compression.FileSystem.dll,Microsoft.CSharp.dll /reference:dist\RepoModSync.exe /out:dist\GuestSmoke.exe tests\GuestSmoke.cs
.\dist\GuestSmoke.exe 'path\to\bepinex.zip' 'path\to\bepinexpack.zip' 'path\to\repolib.zip'
```

For a live check, use two Steam accounts. Host a synced lobby, accept its invite from a vanilla guest, and check that the guest restarts and rejoins the same lobby. Check with English and Korean selected and repeat against a lobby without LobbySync. Record the tested game build and results in the release notes.
