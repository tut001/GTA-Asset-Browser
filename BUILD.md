# Build on Windows
Install .NET SDK 8 and use PowerShell in the repository root. The application targets .NET Framework 4.8; the project obtains reference assemblies via NuGet. Developers may also use the .NET Framework 4.8 targeting pack.

```powershell
./build/Build-Release.ps1
```

This runs the C# tests, compiles the EXE, and stages the portable folder at `staging/GTA Asset Browser`. The GitHub CI workflow also runs the Python worker tests (NumPy and Pillow) without downloading AI models.

```powershell
./build/Package-Release.ps1
```

The ZIP and SHA-256 checksum are written to `dist/`. The GitHub source corresponding to the release tag provides the complete corresponding original application source; retain the license and notices when redistributing.

Do not copy Data, Cache, machine-specific build outputs, private training files or downloaded models into release artifacts. The initial workflow builds unsigned candidates; a Windows smoke test and human source/license review are still required before public release. See SIGNING.md for signing status.
