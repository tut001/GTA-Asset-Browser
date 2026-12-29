# GTA Asset Browser
**By Thor** — portable Windows browser for GTA San Andreas assets.

Search, preview and organize textures and DFF models; copy models with their textures or collision; export transparent previews; manage favorites and projects. Generate an asset library from your own local GTA San Andreas installation. No game assets are bundled.

## Download
Get the portable ZIP from GitHub Releases, extract the entire folder and run `AssetLibrary.exe`. Windows with .NET Framework 4.8 is required. Normal AI (SigLIP 2) uses a separately downloaded portable runtime and model; no Ollama or separate Python installation is required. Filename search works without AI.

## Folder import
Use **+ Add folder** in either workspace to add an existing asset folder, generate from a GTA installation or select standalone GTA SA VER2 IMG archives. Each selected archive creates its own folder; the app offers to add generated folders to both workspaces. In Textures, use **Seamless** to filter horizontal, vertical or two-direction edge matches. These are estimated from texture edges, not a guarantee of invisible tiling.

## Source and development
- [Build instructions](BUILD.md)
- [Privacy](PRIVACY.md)
- [Code signing status](SIGNING.md)
- [Third-party notices](SmartSearch/THIRD-PARTY.txt)
- [Training methodology](Training/README.md)

The original application source is licensed under GPL-3.0-only (see [LICENSE](LICENSE)). Third-party components retain their own licenses. The license does not grant rights to Rockstar Games' assets, trademarks or other third-party content. The project is independent and not affiliated with Rockstar Games. Redistribution of the application is permitted under the applicable license terms; do not redistribute game content without the necessary rights.

Report bugs via GitHub Issues with the application version and steps to reproduce. Do not attach private files or game assets.

## Source preview status
This is an unsigned development source preview. Optional AI calibration/reference tables are withheld pending provenance and redistribution review. The built-in Normal encoder and filename search remain available, but ranking may differ from the private release candidate. Do not treat CI artifacts as a final release.
