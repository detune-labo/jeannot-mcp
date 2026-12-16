# Modeling: design intent and robust part models
Keywords / ES: modelado, intención de diseño, elegir operaciones, extruir, revolución, barrido, recubrir, vaciado, nervio, condición final, errores de reconstrucción, croquis totalmente definido, relaciones, cotas con nombre, operaciones, simetría, redondeo, chaflán, matriz, ecuaciones, sin relación Fija.
Domain map for parts. Details of any command: `sw_docs_search scope=ui`, workflows: `scope=tutorial` (lessons, multibody, equations, configurations, surfaces).

## Design intent first
- Units come from the template: `sw_file new` and `sw_status` say the unit system. IRAM/ISO work is MMGS (mm, g, s);
  if the template is another system, ask whether it is intended (the user may work in inches on purpose) and never
  change it silently; `sw_file new units=mm` creates the part in mm.
- Design intent is how the model must react when a dimension changes. Decide it before sketching: which dimensions are functional,
  what is symmetric, what must stay aligned [S1][S2].
- Put the origin where the part is located or measured from (symmetry center, mounting face, axis). Use the three base planes as
  symmetry planes whenever possible; a sketch started at the origin has its position set [S2].
- **Fully define every sketch** (relations + dimensions control size, shape and position). An under-defined sketch can rebuild in a
  different, wrong shape when something upstream changes [S1][S2]. Prefer relations (symmetric, equal, collinear, tangent) to extra
  dimensions; dimension what the drawing will dimension (functional dimensions).
- **No Fixed relations to define a sketch** (2D or 3D; ES: relación Fija). Fixed geometry is "defined" without saying why it is
  there, and it cannot follow a change. Define position with relations to the origin, base planes, reference geometry or
  existing edges (coincident, along X/Y/Z, parallel, tangent) and named dimensions. If a sketch stays under-defined, find the
  missing relation or dimension; never fix it to finish. In assemblies the same applies: only the base component is fixed
  (guide/assemblies).
- Name the driving dimensions and features. Use equations / global variables for relations between dimensions instead of repeating values.

## Choosing the features (ES: elegir operaciones)
| Shape | Base feature | Notes |
|---|---|---|
| Prismatic, machined from a block | extrude the profile that shows most of the shape | pockets and slots as cuts, holes with Hole Wizard |
| Turned (shafts, flanges, hubs) | revolve a half profile drawn on one side of a centerline (preferred) | the profile reads like the drawing and shows the design; diameters dimensioned as Ø (dimension through the centerline); grooves and undercuts may go in the profile or as revolve cuts; cross holes and flats as cuts. Stacked extrusions are not wrong, only less clear |
| Constant-section long part (profiles, frames) | extrude, or weldments (guide/weldments) | |
| Bent plate | sheet metal (guide/sheet-metal), never a solid that only looks bent | the flat pattern must unfold |
| Thin-walled housing, cast or molded | solid + shell, with draft | draft before shell, fillets last |
| Tubes, wires, pipes, springs | sweep along a path (guide/usage, recipe/conduit-3d-sketch-sweep) | circular profile option; helix for springs |
| Transitions between two sections | loft | guide curves only if the shape needs them |
| Thin supporting walls | rib | so drawings can exclude it from sections |
- Model the features a maker and an inspector recognize: Hole Wizard holes, revolve cuts for grooves, chamfer and fillet
  features. DimXpert and drawing callouts recognize them; a hole drawn as an extruded circle has no thread or callout.
- Threads: cosmetic thread (with its designation) on the cylinder, not a modeled helix, unless the part is 3D printed or
  the thread itself is studied.
- End conditions say the intent: a through hole is **Through All**, not "Blind 50"; "Up To Next" or "Up To Surface" when
  the depth follows another face; "Mid Plane" for symmetric extrusions.

## Sketches (ES: croquis)
- On a base plane or a stable planar face; start at the origin when the part is positioned from it.
- Closed, non-overlapping contours for solids; construction geometry (centerlines, construction lines) for symmetry and
  references. No tiny gaps or overlaps: they make sketches fail or features thin.
- Status: black = fully defined, blue = under-defined, red = over-defined (other colours: unsolved or dangling); the tree
  marks under-defined sketches with (-) and over-defined ones with (+). `sw_check` lists them: fix every one (relations and
  named dimensions; never Fixed).
- Dimensions with names that say what they are (`D_bore`, `L_total`), because equations, configurations and the drawing
  refer to them. In a localized SOLIDWORKS default names are translated ("Croquis1", "Saliente-Extruir1"): never rely
  on them in code (guide/localized-ui).

## Values
- Sizes from the source drawing or the user; never invented (guide/usage 1g). A dimension given with limits: model the
  mean value unless the design intent says otherwise, and say so (guide/reading-drawings).
- Equations and global variables (`"Wall" = 3`) for sizes that depend on each other; linked values instead of the same
  number typed twice.

## Feature strategy
- Order: main body → secondary bodies → cuts and holes → patterns/mirrors → fillets and chamfers last (they depend on edges that change).
- Keep sketches simple: several simple features rebuild and edit better than one complex sketch.
- Holes: Hole Wizard (standard sizes, carries the thread and callout to the drawing) instead of plain extruded circles
  (API: recipe/hole-wizard; a plain hole through all needs the definition path, not HoleWizard5).
- **Every hole located** by named dimensions from the datums or functional faces (or by a pattern whose seed and
  spacing are dimensioned), as the drawing will locate it; a row of holes copied without its position is the usual
  miss. On the drawing every hole needs its size callout and its position (guide/drafting-dimensioning).
- Patterns and mirrors of **features** before copying geometry by hand; pattern the seed feature, not its faces.
- References: reference base planes or stable features, not faces/edges created by fillets or later features.
- Multibody parts are for tools (weldments, sheet-metal groups, mold design, local operations), not a replacement for assemblies.

## Families and variants
- Configurations for variants of one part; per-configuration values or a design table for a family of sizes (recipe/configurations).

## Rebuild errors and warnings
Fix them, never hide or suppress them to finish: a feature with an error (red) or a warning (yellow) breaks the next ones
and the drawing. Usual causes: a reference to a face or edge that a change removed (re-select it, or reference a plane or a
sketch instead), zero-thickness geometry (two bodies touching on an edge or a point: change a size so they overlap or
separate), a fillet larger than its face allows (reduce it, or fillet before the feature that limits it).

## Checks before releasing a part
`sw_check` (no errors, all sketches fully defined) · every hole located from the datums · `sw_measure` (mass and box plausible, material assigned; sizes of the
source checked on the model) · `sw_view view=grid` and a section view for internal shapes · custom properties (description,
material, part number) filled because drawings and BOMs read them · a short list of assumptions (guide/usage 1g).

## Sources
- [S1] Installed SOLIDWORKS help (scope=ui): "Creating Fully Defined Sketches", "Fully Defined Sketches".
- [S2] Installed SOLIDWORKS help (scope=ui): "Design Intent", "Approach to Modeling Overview"; units: "Document Properties - Units".
- The installed help is indexed from the user's own SOLIDWORKS (`sw_docs_search`), so it matches that version: when this
  guide and the installed help disagree, or a command behaves oddly, the installed help wins. Checked against 2026.
