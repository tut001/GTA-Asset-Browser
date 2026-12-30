## GTA Asset Browser — public beta

By Thor | Free, open-source, portable Windows asset browser for GTA San Andreas.

Browse your own game files without having to unpack an entire IMG archive.
The portable download contains the application and numerical search calibration
data, not the original GTA assets or AI model weights.

### Features

- Browse GTA SA installations, IMG archives and extracted asset folders.
- Search textures and 3D models by filename or optional local AI.
- Preview textured 3D models, material textures, alpha and seamless tiling.
- Copy selected textures, models and available collision files; export transparent previews.
- Organize favorite assets and mixed model/texture projects.
- Preview local texture overrides on models in experimental Shading mode.

### Getting started

1. Download the portable ZIP (not the GitHub-generated Source code archive).
2. Extract the entire folder to a writable location and run GTA Asset Browser.exe.
3. Choose + Add folder and select a GTA SA installation, IMG archive or existing asset folder.
4. Use the workspace menu to switch between Textures and Models.

Requires Windows with .NET Framework 4.8. The optional local AI runtime and
model download separately and require additional storage; filename search
works without AI. Initial AI indexing can take time but saved indexes are
reused. Broad material queries combine visual ranking with credible filenames,
including interior wall and wallpaper names. The Cache label opens disk usage and cleanup controls.

### Beta limitations

- AI search and seamless detection are not perfect. Model texture resolution,
  clothing variants and skin poses may vary; some previews may be incomplete.
- Shading mode is experimental: supported saved PSD composites and standard
  image files can be linked; native Paint.NET projects and map-level shader
  previews are not supported yet.
- 3ds Max and Blender docking integrations are planned, not included.
- This beta is unsigned; Windows may show a publisher warning. Verify the
  published SHA-256 checksum and matching source tag. Do not disable security
  software. SignPath approval is pending; no Foundation endorsement is implied.

Please report reproducible bugs in [GitHub Issues](https://github.com/tut001/GTA-Asset-Browser/issues).
Do not attach private files or game assets. Back up your existing Data and
Cache before upgrading. The [source](https://github.com/tut001/GTA-Asset-Browser)
is available under GPL-3.0-only; game assets are not included or licensed.
Read the [code signing policy](https://github.com/tut001/GTA-Asset-Browser/blob/main/SIGNING.md)
and [privacy information](https://github.com/tut001/GTA-Asset-Browser/blob/main/PRIVACY.md).
