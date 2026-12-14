# File exchange: export, import, formats and versions
Keywords / ES: exportar, importar, STEP, IGES, Parasolid, STL, 3MF, DXF, DWG, PDF, versión de archivo, guardar como versión anterior, archivos neutros, impresión 3D, corte láser.
Jeannot: `sw_file save path=<name>.<ext>` exports by extension, only inside the workspace; `sw_file info` tells a file's
SOLIDWORKS version and missing references before opening it. A drawing saved as `.pdf` exports every sheet.

## Which format for what
| Need | Format | Notes |
|---|---|---|
| 3D to another CAD | STEP AP214 or AP242 (.step) | the default neutral format; AP242 can carry PMI (MBD annotations) |
| 3D to a Parasolid CAD (NX, Solid Edge, Onshape) | Parasolid (.x_t) | cleanest geometry, same kernel as SOLIDWORKS |
| Legacy or surface-only exchange | IGES (.igs) | surfaces may arrive open: prefer STEP |
| 3D printing | 3MF or STL | check resolution (chord deviation and angle); mm units; one body per file or as the printer wants |
| Laser, waterjet or plasma cutting | DXF of the flat pattern or the face, 1:1 | no dimensions, no title block, closed contours, bend lines on their own layer if asked |
| 2D to AutoCAD users | DWG / DXF of the drawing | layers and line types map approximately |
| Drawing to read or print | PDF | every sheet; the deliverable for people |
| Viewing without SOLIDWORKS | eDrawings (.eprt, .easm, .edrw) | |

## Versions
- A SOLIDWORKS file opens in the same or a newer version only. A file from a newer version opens view-only (no rebuild,
  change or save): `sw_file info` says it before opening.
- Recent versions can save parts and assemblies as one of the previous releases ("Save As" previous version, check the
  installed help for which ones); otherwise send STEP or Parasolid and say the feature tree is lost.
- Keep the version the user or school asked for; never upgrade a user's files silently (they no longer open in the older
  SOLIDWORKS).

## Importing
- Check units on import (inch files scaled by 25.4 are the classic mistake): measure a known size.
- Run Import Diagnostics on surfaces or gaps; a body that stays a surface or has gaps is not a solid.
- An imported body has no features: FeatureWorks can recognize extrudes, holes and fillets for editing; otherwise model
  changes as new features on top and say so.
- Imported assemblies come in as parts or as an assembly of bodies depending on the option: check before mating.

## Sources
- Installed user help (scope=ui): "Export options", "Import options", "Import Diagnostics", "FeatureWorks", "Save As".
  ISO 10303 (STEP) AP214 / AP242: titles and scope.
