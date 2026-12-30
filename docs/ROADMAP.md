# Post-v1.0 roadmap
A more detailed, original expandable model category tree is planned after
the initial release. Examples include buildings by use, interior objects,
transport infrastructure, nature, industrial objects and construction.
Preserve existing category filters, support both metadata and visual
classification, and rebuild categories locally without copying third-party
catalog content. Avoid adding complexity to the first public release.

## Early follow-up: shader overrides
RC11 includes a larger dedicated shading preview and preview-only single-model material overrides and automatic
refresh on saved changes. Extend this with reliable PDN composite decoding,
broader PSD compatibility, reusable override projects with relative links,
and a map scene preview that can resolve GTA object IDs, positions, rotations,
and model/TXD associations. Read MTA .map XML and a limited static Lua mapping
format; do not execute arbitrary Lua files. Support scoped per-object and
global texture substitutions with explicit preview-only semantics.

## 3ds Max and Blender
Design a small host integration rather than duplicating the index or model
runtime. Start with an optional right-side floating window owned by 3ds Max (pin / unpin); consider native right-side docking after testing the host integration. Keep a responsive preview/list layout. In 3ds Max preserve timeline visibility/size and original
workspace state, restore on close or failure, and support Thor's Tools menu.
In Blender prefer a native add-on with editor/sidebar or separate window
rather than reparenting a foreign WinForms window. Opt-in direct imports
should use host-native importer mechanisms and the existing user-owned
assets. Neither integration is included in RC11.
