# GTA Asset Browser
**By Thor** — portable Windows browser for GTA San Andreas assets.

Search, preview and organize textures and DFF models; copy models with their textures or collision; export transparent previews; manage favorites and projects. Browse your own local GTA San Andreas installation or IMG archives, or generate a separate reusable asset folder. No game assets are bundled.

## Download
Get the portable ZIP from GitHub Releases, extract the entire folder and run `AssetLibrary.exe`. Windows with .NET Framework 4.8 is required. Normal AI (SigLIP 2) uses a separately downloaded portable runtime and model; no Ollama or separate Python installation is required. Filename search works without AI.

## Folder import
Use **+ Add folder** in either workspace to add an existing asset folder, GTA installation, or standalone GTA SA VER2 IMG archive(s). Browsing is cache-backed: the first addition builds an application-managed cache (potentially several GB); subsequent additions reuse a completed cache when source size/timestamp fingerprints match. No external destination is required and original files are read-only. Choose **Generate asset folder** to explicitly export to a separate destination instead. This release does not yet stream every asset directly from an IMG. In Textures, the single **Seamless** dynamic filter includes either or both axes and progressively detects previously unchecked matches. These are edge estimates, not a guarantee of invisible tiling.

## Source and development
- [Build instructions](BUILD.md)
- [Privacy](PRIVACY.md)
- [Code signing status](SIGNING.md)
- [Third-party notices](SmartSearch/THIRD-PARTY.txt)
- [Training methodology](Training/README.md)

The original application source is licensed under GPL-3.0-only (see [LICENSE](LICENSE)). Third-party components retain their own licenses. The license does not grant rights to Rockstar Games' assets, trademarks or other third-party content. The project is independent and not affiliated with Rockstar Games. Redistribution of the application is permitted under the applicable license terms; do not redistribute game content without the necessary rights.

Report bugs via GitHub Issues with the application version and steps to reproduce. Do not attach private files or game assets.
