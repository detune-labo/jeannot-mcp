# File exchange: export, import, formats and versions
Keywords / ES: exportar, importar, STEP, IGES, Parasolid, STL, 3MF, DXF, DWG, PDF, versión de archivo, guardar como versión anterior, archivos neutros, impresión 3D, corte láser.
Jeannot: `sw_file save path=<name>.<ext>` exports by extension, only inside the workspace, says the options it used and
checks the result (below); `sw_file info` tells a file's SOLIDWORKS version and missing references before opening it.
A drawing saved as `.pdf` exports every sheet.

## Which format for what
| Need | Format | Notes |
|---|---|---|
| 3D to another CAD | STEP AP214 (.step, `step_ap=214`) | the default neutral format. AP203 is older (no colours). AP242 carries PMI but is written only by the MBD add-in (Publish STEP 242 File); `step_ap=242` is refused because Save As would write AP203 |
| 3D to a Parasolid CAD (NX, Solid Edge, Onshape) | Parasolid (.x_t) | cleanest geometry, same kernel as SOLIDWORKS |
| Legacy or surface-only exchange | IGES (.igs) | surfaces may arrive open: prefer STEP |
| 3D printing | 3MF or STL (`stl=fine`) | the answer gives format, units and quality: units must be mm; fine for small curved parts; one body per file or as the printer wants |
| Laser, waterjet or plasma cutting | DXF of the flat pattern, 1:1 (`flat=true`) | a part cannot be saved as DXF directly: sheet metal exports its flat pattern (the Flat-Pattern may stay suppressed); other parts go through a drawing view at 1:1. Bend lines come on layer 0 with the outline: `bend_lines=false` for the cutting file, a second file with them if the shop asks. The answer gives entities and extents: check them against the flat size |
| 2D to AutoCAD users | DWG / DXF of the drawing | layers and line types map approximately |
| Drawing to read or print | PDF | every sheet; the deliverable for people |
| Viewing without SOLIDWORKS | eDrawings (.eprt, .easm, .edrw) | |

## Versions
- A SOLIDWORKS file opens in the same or a newer version only. A file from a newer version opens view-only (no rebuild,
  change or save): `sw_file info` says it before opening.
- SOLIDWORKS 2024 and later save a part for the **two previous releases** (2026 → 2025, 2024): `sw_file save
  path=<new name>.SLDPRT version=2025`. It is always a copy under another name (the open document stays the same)
  and the version is read back from the file. Older releases: SOLIDWORKS answers "ok" but writes the current version,
  so Jeannot refuses and deletes it: send STEP or Parasolid and say the feature tree is lost.
- Assemblies and drawings carry references: by hand (File > Save As, Previous Release Check dialog) or Pack and Go;
  `version` takes parts only for now.
- API trap: `IAdvancedSaveAsOptions.SaveAsPreviousVersion` without `ModifyItemsNameAndPath` ignores the new path and
  **overwrites the open file in the old version**; `SaveAllAsCopy = true` keeps the original open.
- Keep the version the user or school asked for; never upgrade a user's files silently (they no longer open in the older
  SOLIDWORKS).

## After exporting: check it
- Neutral 3D (STEP, Parasolid, IGES, SAT) of a part: `sw_file save` reopens it and compares solids and volume
  ("verified: 1 solid(s), volume … mm³"); a WARNING means surfaces or gaps: open it and run Import Diagnostics.
- PDF of a drawing: pages counted against sheets. Then read it zoomed in (`sw_view`, guide/drafting-standards).
- DXF: entity count and extents; compare the extents with the flat size or the part.
- STL/3MF: format, units and quality are reported; open it in the slicer if the user can.
- Say in the report which files were checked and how.
- Exported files carry metadata: a DXF/DWG keeps the PC's user name in its drawing properties, and SOLIDWORKS files keep
  author and properties. Mention it when files go outside the user's organization.

## Importing
- Check units on import (inch files scaled by 25.4 are the classic mistake): measure a known size.
- Run Import Diagnostics on surfaces or gaps; a body that stays a surface or has gaps is not a solid.
- An imported body has no features: FeatureWorks can recognize extrudes, holes and fillets for editing; otherwise model
  changes as new features on top and say so.
- Imported assemblies come in as parts or as an assembly of bodies depending on the option: check before mating.

## Sources
- Installed user help (scope=ui): "Export options", "Import options", "Import Diagnostics", "FeatureWorks", "Save As",
  "Saving SOLIDWORKS Documents as Previous Versions", "Publish to STEP242 PropertyManager".
- Installed API help: IAdvancedSaveAsOptions (SaveAsPreviousVersion, ModifyItemsNameAndPath, SaveAllAsCopy),
  ISldWorks::VersionHistory (release codes: 2024 = 17000, 2025 = 18000, 2026 = 19000), IPartDoc::ExportToDWG2
  (sheet-metal bits: 1 geometry, 4 bend lines), System Options > Export > STEP / STL. Verified 15/12 on 2026.
  ISO 10303 (STEP) AP214 / AP242: titles and scope.
