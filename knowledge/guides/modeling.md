# Modeling: design intent and robust part models
Keywords / ES: modelado, intención de diseño, croquis totalmente definido, relaciones, cotas con nombre, operaciones, simetría, redondeo, chaflán, matriz, ecuaciones, sin relación Fija.
Domain map for parts. Details of any command: `sw_docs_search scope=ui`, workflows: `scope=tutorial` (lessons, multibody, equations, configurations, surfaces).

## Design intent first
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

## Feature strategy
- Order: main body → secondary bodies → cuts and holes → patterns/mirrors → fillets and chamfers last (they depend on edges that change).
- Keep sketches simple: several simple features rebuild and edit better than one complex sketch.
- Holes: Hole Wizard (standard sizes, carries the thread and callout to the drawing) instead of plain extruded circles.
- Patterns and mirrors of **features** before copying geometry by hand; pattern the seed feature, not its faces.
- References: reference base planes or stable features, not faces/edges created by fillets or later features.
- Multibody parts are for tools (weldments, sheet-metal groups, mold design, local operations), not a replacement for assemblies.

## Families and variants
- Configurations for variants of one part; per-configuration values or a design table for a family of sizes (recipe/configurations).

## Checks before releasing a part
`sw_check` (no errors, all sketches fully defined) · `sw_measure` (mass and box plausible, material assigned) · `sw_view view=grid` ·
custom properties (description, material, part number) filled because drawings and BOMs read them.

## Sources
- [S1] SOLIDWORKS Help, "Creating Fully Defined Sketches": https://help.solidworks.com/2021/english/SolidWorks/sldworks/t_creating_fully_defined_sketches.htm
- [S2] SOLIDWORKS Help, "Design Intent": https://help.solidworks.com/2021/english/solidworks/acadhelp/c_Design_Intent.htm
  and "Introducing SOLIDWORKS" (official guide): https://my.solidworks.com/solidworks/guide/SOLIDWORKS_Introduction_EN.pdf
