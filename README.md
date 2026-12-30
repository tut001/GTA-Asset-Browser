# GTA Asset Browser
**By Thor** — portable Windows browser for GTA San Andreas assets.

Search, preview and organize textures and DFF models; copy models with their textures or collision; export transparent previews; manage favorites and projects. Browse your own local GTA San Andreas installation or IMG archives, or generate a separate reusable asset folder. No game assets are bundled.

## Download
Get the portable ZIP from [GitHub Releases](https://github.com/tut001/GTA-Asset-Browser/releases) (choose the application ZIP, not the automatically generated source-code archive), extract the entire folder and run `GTA Asset Browser.exe`. Windows with .NET Framework 4.8 is required. Normal AI (SigLIP 2) uses a separately downloaded portable runtime and model; no Ollama or separate Python installation is required. Filename search works without AI. The first AI analysis can take time and optional AI files require additional disk space. The initial beta is unsigned; see [signing status](SIGNING.md).

## Folder import
Use **+ Add folder** in either workspace to add an existing asset folder, GTA installation, or standalone GTA SA VER2 IMG archive(s). GTA and IMG sources now use direct read-only archive catalogs: metadata and compressed texture fingerprints are recorded without extracting DFF/TXD/PNG files. Preview and AI load data on demand from the original archives. Only selected assets are materialized for clipboard/drag-and-drop/export. Add a changed archive again to refresh its catalog. Native format/alpha metadata can be approximate. Identical texture detection compares the highest-resolution native raster, ignoring lower mip levels; smaller archive search result sets also compare exact decoded pixels. Cross-format equality with separately exported PNGs is not guaranteed. Previously saved AI vectors are reused for equivalent base rasters. Model catalogs prepare in the background when new sources are added.

Choose **Generate asset folder** only when a separate extracted library is desired; this remains a disk-intensive operation. Browsing and filename search never require full AI indexing. Texture semantic search starts analysis on demand (or use Settings > Analyze textures); Model AI analysis starts automatically while the Models workspace is idle. It yields to browsing and resumes when the workspace is active again. Saved vectors remain available. Texture and model workspaces share folders. The compact library catalog keeps the previous JSON as a migration snapshot; use Rescan to refresh files changed externally. In Textures, use **Seamless** to filter either or both axes.

## Source and development
- [Build instructions](BUILD.md)
- [Privacy](PRIVACY.md)
- [Code signing policy and status](SIGNING.md)
- [Third-party notices](SmartSearch/THIRD-PARTY.txt)
- [Training methodology](Training/README.md)

The original application source is licensed under GPL-3.0-only (see [LICENSE](LICENSE)). Third-party components retain their own licenses. The license does not grant rights to Rockstar Games' assets, trademarks or other third-party content. The project is independent and not affiliated with Rockstar Games. Redistribution of the application is permitted under the applicable license terms; do not redistribute game content without the necessary rights.

Report bugs via GitHub Issues with the application version and steps to reproduce. Do not attach private files or game assets.

**Live shader preview (experimental):** In Models, open Display > Shading mode. Link a local texture image or compatible saved RGB/grayscale PSD to an existing material; the preview updates on subsequent saves. No game files are modified. See release notes for format limitations.

**Favorites and visibility:** Favorites combines saved models and textures. The Visibility dropdown holds the hide filters. Texture and model browsers share the selected folder.

**Disk cache:** click the cache size in the lower-right of either browser workspace, or open Settings > Manage disk cache. The dialog separates direct archive catalogs, legacy extracted archives, thumbnails, and AI data, and lists cache folders by size. Thumbnail cleanup does not reset analysis. For direct catalogs, a small metadata-only recovery copy is kept in Data; closing the app and deleting Cache no longer loses the catalog if the original source is unchanged. Existing missing catalogs from older releases must be re-added once. Explicit removal of unused archive caches requires confirmation and leaves registered folders, favorites and projects intact.
