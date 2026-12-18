# Changelog

## 0.4.0 — 2026-12-17
- **Fixes from the flange regression (17/12):**
  - `sw_feature swFmHoleWzd`: a face given with `at` is selected with its pick point (a ray landing on it), which the
    Hole Wizard uses as the hole location; before, CreateFeature returned null. Without `at` it fails with how to do it.
  - Patterns: `sw_check` (and `sw_feature` right after creating one) warns when pattern instances overlap; `sw_feature`
    reports the real angle between circular instances, and its description gives the selection marks and says that with
    EqualSpacing, Spacing is the total angle (8 holes given 45deg landed on top of each other, and sw_check said OK).
  - `sw_feature swFmRevolution|swFmRevCut` (FeatureRevolve2; axis = the sketch's only centerline or an item with mark 4)
    and `swFmCosmeticThread` (InsertCosmeticThread3; reports the diameter of the edge it starts on).
  - `sw_sketch`: an exception aborts and deletes the partial sketch, as the other errors did; a call with plane/face while
    a sketch is still open fails instead of drawing into it (every entity came out twice). A failed revolve closes the
    sketch it left open. A sketch segment picked by point is retried as EXTSKETCHSEGMENT and after a redraw.
  - DimXpert annotation views that look the same way, turned about it: a drawing view takes the annotations of one only
    (datum A and flatness never reached the section). `sw_dimxpert views` warns about them and `move to=<view>` picks
    the one with most annotations; `sw_drawing annotations` names the twin and the move to make. An exact annotation
    name no longer also matches longer ones.
  - `sw_drawing annotations source=model` lists what it brought by sketch and view, and how to remove it; the parameter
    description names the `dims` filter. Every thread diameter of the views gets its callout back on each import.
- Guide `assemblies`: checks for every bolted joint (clearance hole per ISO 273, bolt length against the grip, thread
  engagement, washers, how to measure them, fastener interferences) and names and numbers (file name as part number,
  custom properties, mate names, folders, configurations).
- `sw_mate insert`: the first component (the fixed base) goes origin on origin with its planes aligned, as the UI does;
  before, it was fixed with its bounding-box centre on the assembly origin (off by half the part for a part whose
  origin is at a corner).
- `sw_file save`, exports:
  - `version=2025|2024`: a copy of a part for an older SOLIDWORKS, version read back from the file; a release it cannot
    write (SOLIDWORKS answers ok with a current file) is refused and the file deleted; the open file is never overwritten;
  - `step_ap=203|214` (AP242 refused with the reason: MBD add-in), `stl=coarse|fine`; system options restored after;
    the answer says the options used (STEP AP, STL format, units, quality; warns when STL units are not mm);
  - `flat=true`: DXF/DWG of a sheet-metal flat pattern (`bend_lines=false` for the cutting file), with entity count
    and extents; a part saved as .dxf says to use the flat pattern or a drawing;
  - checks: neutral 3D of a part reopened and compared (solids, volume); PDF pages counted against sheets.
- Guide `file-exchange`: the above, checks after exporting, metadata in exported files.
- Setting a material whose library name carries a suffix ("6061-T6 (SS)") warns that a title block linked to it shows
  the suffix, and says to write the designation in the part's `Material` property. Guide `materials`: IRAM steel
  designations (same numbers as SAE), library suffixes, the material's condition (treatment, hardness) and what the
  final report must say about it; guide/usage 1g asks for the material in every report.
- `sw_file new` reports the new document's unit system and, when the template is not MMGS and no `units` was given,
  asks to confirm it with the user instead of going on (or changing it) silently.
- Guide `modeling`: units from the template, every hole located from the datums, revolve preferred for turned parts
  (stacked extrusions not wrong), sources point to the installed help, which wins over the guide.
- **New recipe `hole-wizard`:** a plain hole through all (clearance, drilled) is made with `CreateDefinition` +
  `InitializeHole` + `CreateFeature`, because `HoleWizard5` returns null for that case; blind, counterbore, extra locations
  and dimensioning the location sketch are covered too. Linked from guide/modeling and guide/index.
- **Reviewed against the official MCP server guidelines** (Anthropic's `mcp-server-dev` plugin):
  - every tool has annotations: `title`, `readOnlyHint`, `destructiveHint` for the tools that can delete or overwrite, and
    `openWorldHint` false (local only);
  - errors say what to do next (`next:` with the tool to use);
  - descriptions describe instead of instructing, and name the sibling tool to use instead (`sw_call`/`sw_run` →
    `sw_feature`/`sw_sketch`; a part's frames → `sw_dimxpert`).
- **The active document cannot change under the agent:** if another document became active between two calls (the user
  switched windows), tools that modify refuse to run until `sw_file activate` names the one to work on; read-only tools
  go on with a warning. Before, a task went on in the wrong document.
- **Materials are checked:** `SetMaterialPropertyName2` keeps the previous material, without error, for any name not in the
  UI language (English included). `sw_call SetMaterialPropertyName2` and the new `Sw.Material(doc, name)` accept the
  English or the localized name, read it back, and fail with the closest names when it does not exist.
- `sw_dimxpert defaults mmc=false position_mmc=false`: no Ⓜ added by the scheme to frames of features of size, their datum
  references and positions (it added them unasked).
- `sw_drawing annotations hidden_features:true`: SOLIDWORKS leaves out the annotations of features it classes as hidden,
  and it does so with faces in plain view (the runout frames of a hub split by a thread undercut never reached the
  section; an agent then drew one by hand). The report suggests it when a view on the sheet looks the right way and
  annotations are still missing. Each view whose annotation view still has annotations off the sheet is imported once
  more after a rebuild. The "N of M on this sheet" count no longer counts dangling annotations.
- `sw_dimxpert list` says where each feature's faces are (`Z 23..38`): two features of one size (the two Ø40 of a hub
  split by a groove, each with its own runout) can be told apart and the extra frame deleted. `scheme` warns when a frame
  still has Ⓜ although `mmc=false` (seen on a chamfered bore; cause not isolated).
- Tests: paths leaving the workspace (`..`, UNC, another drive) are refused; material by English name and unknown name;
  the active-document guard; error hints.
- **A project's own configuration:** `JEANNOT_CONFIG` (set in the `env` of the project's MCP registration) names its
  `jeannot.config.json`, read before the shared one: its workspace and its read-only folders (subfolders included). A
  name that does not exist is reported by `sw_status`, not silently replaced.
- `sw_file action=info path=`: what a file is before opening it: its format version against the installed SOLIDWORKS
  (a newer one opens view only), and for assemblies and drawings their references, the missing ones named.
- `sw_file open`: a file from a newer SOLIDWORKS says so (view only: no rebuild, change or save), and load errors and
  warnings are named instead of given as numbers.
- `sw_addin` lists **SOLIDWORKS Motion** (a COM class in no AddIns key) and **SOLIDWORKS MBD** (built in, loaded by name;
  state shown as `[?]`, start-up flag in its own key), which were missing; add-ins known only by a class name
  ("FuncFeatApp Class") show their DLL. Motion and MBD load and unload by title.
- `tests/integration.ps1` unloads Simulation after its study unless it was already on (the user's add-ins stay as they were).
- New guide `addins`: each add-in's use, how the API reaches it (entry points checked by reflection) and what Jeannot
  covers today.
- **Evaluation exercises** in `exercises/`: four original statements with expected answers and acceptance criteria
  (turned flange with DimXpert and drawing, bracket from an incomplete spec, shaft assembly with Toolbox parts and
  section, sheet-metal bracket with a DXF flat pattern), to be solved by a new agent at each release.
- **Knowledge:** new recipes `drawing-section-scope` (assembly sections: components not cut, auto hatch, arrow side, label
  CORTE), `conduit-3d-sketch-sweep` (conduits and cables without Routing, defined by relations and dimensions, not Fixed)
  and `routing-conduit-api-limits` (what the Routing API can and cannot do for conduit). `assembly-section-hatch` corrected:
  the section scope works when the section is made with an empty array instead of `null`; face-by-face unhatching is now
  only a fallback. Recipes learned with `sw_learn` take precedence over bundled ones of the same name: remove local copies of
  these three from `%LOCALAPPDATA%\jeannot\recipes` after updating.
- **Criteria in the guides** (learned with the user, until now only in an agent's private notes):
  - `modeling`: no Fixed relations to define sketches; relations to reference geometry and named dimensions.
  - `drafting-standards`: hidden edges by view type (IRAM practice; ISO/ASME allow leaving them out), the opposite view with
    fewer hidden edges, never dimension what is not visible (make a section), a part's datums and frames imported from
    DimXpert and never drawn, every datum and frame checked zoomed in before issuing.
  - `usage`, new section 1g "Working rules": tools first, no invented data, assumptions and shortcuts always reported,
    verify before saying something does not exist, check the UI before asking the user for a manual step.
- **Knowledge map:** `guide/index` says what to read before each task (criteria guides, verified recipes, main tools). The
  server instructions and the four prompts point to it; prompts ask for the assumptions and shortcuts at the end.
  `knowledge/COVERAGE.md` (for maintainers) lists, per topic, the guide, recipes, tool, tests, bench exercise and gaps.
- **Searching guides and recipes in Spanish works:** accents are folded on both sides (words such as "sección" or "caño"
  were split at the accented letter), Spanish stop words are dropped, a note matching most of the words is listed after
  those matching all (marked `[3/4 words]`), and no match says so instead of an empty answer. The help index is unchanged.
  Every guide and recipe now has a `Keywords / ES:` line (15 had none).
  Light stemming on both sides: another form of a word finds the note ("desplegado" finds "desplegar").
- **Drafting guides, split by subject** (ISO as the base, IRAM equivalents, ASME differences, Spanish keywords):
  `drafting-standards` is now the start page (map of ISO / IRAM / ASME standards by topic, which guide covers what, the
  review checklist); new `drafting-sheets` (sizes, title block, lines, lettering, scales), `drafting-views-sections`
  (projection, choice of views, hidden edges, other views, sections), `drafting-dimensioning`, `drafting-tolerances`
  (size tolerances, fits, ISO 2768, geometrical tolerances, datums, DimXpert), `drafting-threads-finishes-welds` and
  `drafting-assemblies` (parts list, balloons).
- New guide `reading-drawings`: what each kind of source gives and risks (CAD PDF, photo or scan of a drawing, low
  resolution, hand sketch, photo of a part, 3D view), title block and notes first (third angle, inch, ASME), limits modeled
  at the mean value and said so, ambiguities confirmed before modeling, the model checked against the source.
- Guide `modeling` extended: choosing the base feature by shape, features a maker recognizes (Hole Wizard, cosmetic
  threads), end conditions that say the intent, sketch practice and status colours, named dimensions, values (never
  invented, limits at the mean), rebuild errors and how to fix them.
- New guides `materials` (never chosen silently; designations SAE/AISI/AA with approximate EN equivalents; library
  names; mass check by density) and `file-exchange` (format for each need, SOLIDWORKS versions, importing). Guide
  `assemblies` extended: building with `sw_mate` and `sw_toolbox`, bottom-up vs top-down, component patterns, flexible
  sub-assemblies, checks before releasing.
- `tests/protocol.ps1` checks the knowledge base: every guide and recipe in `guide/index`, every `guide/…` and `recipe/…`
  reference resolves, Spanish keywords present, no byte order mark (one recipe title carried it into the resource list).

## 0.3.1 — 2026-12-11
- **Datums on a dimension now drawn as ISO 5459 asks** (found by the user on the flange drawing):
  - `sw_drawing datum dim= at=` left the triangle floating mid-dimension over the arrow when `at` moved the box (SOLIDWORKS
    keeps the triangle where the dimension was picked). The dimension is now picked at the end nearest `at`, the triangle
    rests on that extension line, the box goes outside in line with the dimension, and the result is checked; a box that
    lands on another annotation is reported. The dimension is picked exactly at its arrow's tip (SOLIDWORKS puts the
    triangle where the dimension was picked: 1 mm inside left it across the line), and a dimension with its arrows outside
    gets them inside (the outer arrow pointed at the triangle).
  - Checks are strict: a triangle more than 0.3 mm off its extension line is reported, and so is an outer arrow pointing at it.
  - New datum checks in `sw_check` (drawings), `annotations`, `arrange` and `datum`: a triangle floating on a dimension line,
    a box on the inner side of its dimension, a DimXpert datum still on a cylinder's surface (the leader "Dimension" edit not
    done in the part: now readable on the drawing), and a datum letter or frame present twice (drawn on the drawing and
    imported from DimXpert).
  - Recipe `dimxpert-datum-on-dimension` and the usage guide: how it must look, how it is checked, the trap.
- **A part's datums and frames belong in its DimXpert** (raised by the user: the flange drawing had them all drawn on the
  drawing, with no link to the part). `sw_check` (drawings), `annotations`, `arrange`, `datum` and `frame` now flag every
  datum or frame drawn on a part's drawing, with the way to make it in the part (`sw_dimxpert`, or by the user with
  `sw_progress teach=` when the API cannot). The messages, guide and recipes that suggested drawing them on the drawing
  as a way out now say to make them in the part.
- The check "DimXpert datum still on a cylinder's surface" read the leader from the datum's attachment, which is right only
  just after the import: once the drawing is opened again, a datum with the leader "Dimension" is attached to the face too,
  and was reported. It is now told by where its triangle is: at the tip of a size dimension of that cylinder, or not.
- `sw_drawing annotations`: DimXpert annotations that came into a section looking the opposite way of their annotation
  view were listed as "not on the sheet" next to "26 of 27 on this sheet"; the ones on the sheet are now told by name.
- `sw_drawing edit do=delete`: after the drawing's part had been the active document, deleting a selected annotation
  returned False; the drawing goes back to editing its sheet and tries again.
- `sw_drawing annotations source=model`: a section just made got no model dimension and the front view took them all
  (the import rebuilt the drawing after drawing it again, which left the section undrawn). The drawing is now rebuilt
  first and then drawn.

## 0.3.0 — 2026-12-11
- **Found by the final regression (flange and shaft-pulley assembly built from scratch with the tools, 10/12):**
  - `sw_toolbox` bearings without a cage came out with one ball: once the races are bodies of their own, the balls'
    feature pattern has nothing to merge into and fails. Such a pattern is now made again as a body pattern with the same
    axis, count and spacing, its name and dimension names kept so the master's equations still drive it; the part is
    checked again after the races are separated and never saved broken (it was, and a second `make` of the size failed).
  - `sw_drawing frame dim=`: when a dimension's lines are shared with a neighbour, the fallback selected it without a
    point and the frame landed loose at the sheet's 0,0 (its leader there). It is now selected by name with a point;
    `frame` says where it landed and warns when it is off the sheet, hangs from 0,0, or sits on its dimension's text.
  - `sw_drawing annotations` shows the thread callout also when the cosmetic thread starts on a chamfer's edge (Ø40 on
    an M42): the callout's own size is compared too.
  - `sw_drawing balloons` read the parts list's rows from the wrong place and never warned of parts left without a
    balloon (the key of the assembly); the rows now come from the BOM feature.
  - `sw_progress` with `teach` and other fields in one call (task, step, done) dropped all but the request; they are
    now applied in order: the rest, the request, then done.
  - `sw_call` and the `calls` of `sw_feature` take `args` as a list in parameter order (`[0]` for `Initialize(FilletType)`),
    besides `{name: value}`.
  - `sw_feature` with a type created by an Insert method (chamfer, cosmetic thread) names the exact call to make.
- **Corrections by hand are listed, not lost** (user's request 10/12): what Jeannot cannot finish alone goes to a list at
  the top of the task report and in the answer to `sw_progress done`, for a person to check: dimensions `sw_drawing`
  found no free place for, a demonstration nobody answered, or anything the agent adds with `sw_progress manual=`.
  `sw_progress teach` waits 20 s (`teach_start_s`) for the user to react (typing in the window, clicking it, selecting or
  opening a command in SOLIDWORKS) before leaving the request as a correction by hand; a reaction keeps the full wait.
- **The cutting line of a section is drawn whole** (user's catch, 11/12): ISO 128-44 / IRAM 4507 draw the cutting plane as
  a chain line across the view; SOLIDWORKS drew only the two ends unless the drawing's section line style is "standard
  with connector", which `sw_drawing section` now sets.
- `sw_view` renders at a fixed size with the window's proportions: pictures no longer change with the SOLIDWORKS window's
  size or the Windows display scale (found by the visual regression after a restart: every case "changed").
- `sw_drawing` brings the drawing back to the front after each action: rebuilding a referenced model could leave the
  part in front, and the next tool acted on it (a part saved as .SLDDRW, a sheet captured as the 3D part).
- `tests/visual.ps1 -Only a,b` takes a list and fails when it names no case (it said "all cases match" having run none).
- **`sw_dimxpert views`:** lists the part's annotation views and their DimXpert annotations; `move=[…] to='front'` moves
  annotations to the annotation view a drawing uses (an annotation in a view the drawing does not use never reaches the
  sheet: the flange's datum A and flatness were in "top"). `sw_drawing annotations` names what stayed out and gives the call.
- **Datums on a cylinder:** ISO 5459 puts the datum of a feature of size on its size dimension line; DimXpert does it with
  the leader type "Dimension", which the API cannot set (InsertDatum with the dimension selected, SetAttachedEntities and
  the macro recorder were tried). `sw_dimxpert datum` and `scheme` name such datums and give the exact request to ask the
  user in teach mode.
- **Visual regression (`tests/visual.ps1`, user's request 9/12):** drawings are built with the tools and their sheets
  compared, picture against picture, with references the user approved (changes drawn in red). Text checks say what
  Jeannot reports; this says what it draws. The disc case ships in `tests/visual-cases.json`; cases on one's own models
  live outside the repository.
- **`sw_drawing annotations` gives the same drawing every time** (found by the visual regression: 3 runs in 5 differed):
  model dimensions are inserted into sections before their parent view (inserting into the parent first left the section
  to be regenerated, and SOLIDWORKS then inserted nothing, without an error); imported annotations are counted only after
  the views are drawn again (counted before, they read 0 and a second import doubled them); an import that truly brought
  nothing is tried again after rebuilding the model, and the drawing is made active again. `sw_drawing new` rebuilds a
  model it had to open, so the views come with its DimXpert annotations.
- `sw_image` PDF: the cause of the old hang is known (a process that used Windows.Data.Pdf hangs in its teardown, beyond
  even taskkill): the renderer child always ends with TerminateProcess and the server never waits on it without a limit
  (output read with a timeout). A broken PDF is reported; the test checks no renderer process is left behind.
- `sw_file close` keeps unsaved work: a document with real changes (or never saved) closes only with `discard:true`;
  documents only rebuilt (assembly references, read-only) close without it and are listed apart.
- `sw_drawing section` follows the section conventions (ISO 128-44, IRAM 4507/4509): label CORTE A-A in a Spanish
  SOLIDWORKS; arrows pointing to the section in first angle (the cutting direction is reversed if needed); section scope in
  assemblies (fasteners left uncut by default, `exclude=[names]` for shafts, keys…) with auto hatching of adjacent parts.
  Fixes an assembly section coming out uncut. `sw_toolbox make` marks fasteners `IsFastener=1`. Guide
  drafting-standards: new "Sections and cuts".
- Rolling elements are not hatched in sections (ISO/IRAM): `sw_toolbox make` builds a bearing's races as bodies of their own
  (a Toolbox bearing is one merged solid) and names the rolling bodies; `section` leaves those unhatched. Each hatched face's
  component is now found by geometry (its edges lie on that body's faces), which `nohatch` uses instead of comparing areas.
- **`sw_drawing section` line in the right place:** the cutting line was drawn from the model origin at the view's
  scale, but a view's sketch starts at the view's position in sheet units; a horizontal section of the Brida (origin on
  face A) missed the part, came out unhatched and broke the sheet. A section with nothing hatched now says why.
- **`sw_drawing arrange` makes room (user's review, 9/12):** a view the arranged dimensions run into is moved away
  (8 mm clear, never off the sheet: what it cannot take, the dimensioned view takes the other way; an aligned view that
  followed is put back); the view's label (SECCIÓN A-A) goes below its dimensions, and when that would land on the title
  block or off the sheet the views' row is raised.
- **`sw_drawing section replace=` (user's criterion, 9/12):** a view with several dimensions on hidden faces is replaced
  by a section looking the same way, in its place, with the annotations arranged (the view for the cutting line
  leaves room for the diameters); the hidden check waits for SOLIDWORKS to
  finish a view's silhouettes (right after an import some are missing) and judges a cylinder by axis and radius.
- **`sw_drawing sheet` (1b.11):** lists the sheets and deletes or clears one safely: without `confirm:true` it only says
  what would go, and checks afterwards that it went (the real case had to select everything on the sheet by hand).
- **`sw_drawing` views at the scale asked for (1a.14):** the cause of the 1:2 sheet was SOLIDWORKS' "automatically
  scale new drawing views" option; it is off while views are made (restored after), instead of resetting the scale later.
- **Dimensions on hidden faces flagged (IRAM, user's review 9/12):** `sw_drawing annotations`, `edit` and `sw_check`
  name the dimensions that stand on a face the view hides (a bore seen from the side) and point to a section.
- **`sw_drawing` hidden edges as IRAM draws them (user's review, 9/12):** orthographic views show hidden edges dashed;
  sections and axonometric views show none (they used the template's mode); `hidden:` overrides it.
- **`sw_drawing` edits what is on the sheet (the Brida's one-off scripts, decision 1a.7):** `edit` lists the sheet's
  dimensions, frames, datums and notes (not the title block's) and moves, deletes, retexts or makes basic the one picked
  by kind, text, value or view, refusing an ambiguous pick with a numbered list. `annotations` keeps only `dims=[…]`,
  makes them `basic:true`, and shows a cosmetic thread's callout (M42x1,5-6g) on its diameter. `note width=` wraps a
  note at words to a width in mm.
- **`sw_toolbox` takes no default:** every choice a size leaves open is asked for at once, with an `options` example;
  `custom:true` makes a non-standard size (own configuration, marked in the description and the answer); descriptions
  in Spanish when SOLIDWORKS is (`description=` by hand); the master comes from its exact folder (standard, category,
  type) with a search by name only as a fallback that says so; `sw_check` lists the master's own under-defined
  sketches (bearings' "Clipboard") apart instead of as problems.
- **Model orientation (Y up / Z up):** `sw_status` and `sw_measure` give the up axis and the direction each standard
  view looks along, and warn when the planes are not the Y-up ones; `sw_drawing annotations` names the standard view
  that would take the DimXpert annotations left out (with Z up they look along +Z: the top view, not the front one).
- **`sw_mate`, assembly mates by geometry (found in the start-up tests, 9/12):** insert a component (the first one is
  the fixed base part, every later one floats, also through `sw_toolbox assembly=`), add coincident, concentric,
  parallel, perpendicular, tangent, distance and angle mates between faces/edges selected by shape or base planes of
  the assembly or a component, list components and mates, delete a mate. A mate that over-defines is named with the
  mates it conflicts with. `sw_check interference=true` lists fastener (thread) interferences apart from real ones.
- **Progress window history scrolls:** the mouse wheel over the history goes back to older steps (400 events kept),
  with a thin scroll bar; while reading older ones, new events do not move them.
- **`tests/progress.ps1`** warns before it moves the mouse pointer and repeats the edge drag if the mouse was moved.
- **The integration test runs as one task in the progress window:** one Jeannot process over MCP for the whole run,
  a step per section, Stop ends the test; one temporary workspace and report folder. At the end the result stays in
  the window until the user presses OK (3 minutes at most; `-NoWait` for unattended runs).
- **Clearer sketch and drawing messages:** an over-defined sketch names the relation or dimension that broke it
  (`over-defined by: …`) and lists the ones `in conflict`; a dimension SOLIDWORKS silently made driven (reference)
  because it would over-define the sketch is flagged `<- driven`; dimensions are reported with the sketch's final name;
  a coincident relation between points that already coincide gives a note instead of a warning; `nohatch` lists the
  view's components when none matches; `bom` strips `<FONT>` tags from the descriptions.
- **Parameters sent as text (found in the start-up tests, 9/12):** MCP clients send a parameter missing from a tool's
  schema, and sometimes a typed one, as text. Every call now turns such values back into numbers, booleans and JSON by
  the schema type (text parameters are left alone), and reports parameters the tool does not read instead of ignoring
  them. Fixes: `sw_dimxpert defaults` took `perpendicularity`, `position`, `runout`… as meters (0.05 became a 50 mm
  frame; now in the schema too); lengths given as bare text in shape selections and DimXpert are document units;
  `sw_drawing` takes a view number given as text (`from:"1"`) and a literal `
` in notes; `sw_toolbox sizes` also
  filters by values under `options`.
- **New tool `sw_drawing`:** the target drawing placed by geometry: `new` (sheet size, format, scale kept after the first
  view, first angle, decimal comma, centre lines), `views`/`projected`/`move`/`scale`/`list` (centres in sheet mm,
  directions, overlaps), `section` through a model point + `nohatch` for components, `annotations` (DimXpert, with a
  report of what could not come in and why, or model dimensions) + `arrange`, `centermarks`, `axis`, `datum` and `frame`
  on a drawn edge or on the dimension of a value, `bom`, `balloons`, `title` (fills properties, lists the title block's
  fields), `black`.
- **Found in the 0.3.0 regression (brida and shaft-pulley assembly from scratch):** `sw_sketch face=` takes a face by
  shape; `sw_dimxpert delete` (by type, value or feature size) removes what the scheme made and the drawing does not
  ask for; `sw_drawing note` (sheet notes) and `black` also on them; `balloons` balloon every part (leaders on faces,
  square layout: the defaults ballooned only the fasteners) and say when the BOM has parts the view does not show;
  `frame dim=` falls back to selecting the dimension itself when its lines are shared; the DimXpert import report
  points to the side of the section instead of comparing rotations; `sw_toolbox` reads size `6` as `M6` (it took the
  washer whose outside diameter is 6).
- **New tool `sw_toolbox`:** Toolbox standard parts from the Toolbox database (read with Windows' own SQLite, read-only):
  `browse` (standards, types, search), `sizes` (filtered by bore, OD…), `make` (one workspace file per type, one
  configuration per size, values from the size tables, Toolbox conditions evaluated, display choices suppress features
  in that configuration, master never saved; optional insertion into an assembly). Choices the table does not have are
  refused with the valid ones; choices that drive no dimension default to the first and are reported.
- **New tool `sw_dimxpert`:** DimXpert on the target part in the order that survives a reopen: `clean` (and save),
  `defaults` (frame and dimension values before the scheme), `datum`, `scheme` (turned/prismatic, geometric/plus-minus,
  without counterbores and compound holes by default; a second scheme is refused), `size`/`location` (limits, bilateral or
  symmetric tolerances by nominal or name; new size or distance dimensions), `list`. Every action ends with the DimXpert
  check. Frames the API leaves dangling are not offered.
- **Selection by shape** in every `select` list: `{"face":"plane","normal":"+Z","offset":"35.5mm"}`,
  `{"face":"cylinder","diameter":"20mm","axis":"Y"}`, `{"edge":"circle","diameter":8,"all":true}`… with `near`, `largest`,
  `smallest`, `nth` or `all` when several match (otherwise the call lists them). Works in assemblies with
  `"component":"<name>"` (assembly coordinates). No pick points, no translated names.
- **New tool `sw_image`:** reads the drawing to model from a picture or a PDF page, without SOLIDWORKS. Actions: `info`,
  `view`/`crop` (a region enlarged up to 1600 px), `grid` (labelled px grid), `calibrate` (px/mm, kept per image or page) and
  `measure` (segments in mm). PDF pages are rendered by Windows (`Windows.Data.Pdf`) in a separate `jeannot.exe` process; the
  paper size is recognized and, until calibrated, the scale is mm on the paper. Recipe `drawing-reading` uses it.
- **Icon:** new logo. At 16–24 px (taskbar, title bar) a redrawn version, with a solid J and short thick axes, so the axes
  can still be told apart.
- **Tests:** `%JEANNOT_WORKSPACE%` replaces the configured workspace (the tests save in a temporary folder).
- **`sw_addin` lists the built-in add-ins registered under `HKLM\SOFTWARE\SolidWorks\Applications`:** SOLIDWORKS Routing
  and SOLIDWORKS Utilities were missing, so Routing was reported as not installed. File translators listed there are skipped.

## 0.2.1 — 2026-12-06
Fixes and checks found while testing on SOLIDWORKS 2026 (Spanish UI), and a redesigned progress window.
- **Add-ins:** `sw_addin` now finds add-ins registered only by CLSID with a path relative to the install folder (Toolbox Library
  and Utilities were reported missing). States `[on]` / `[dll]` / `[off]`; load and unload are verified and explained (missing
  DLL, license); `startup:true|false` loads an add-in at every SOLIDWORKS start.
- **Target document:** `sw_file new|open|activate` set the document the tools act on. `activate` also works for parts loaded
  only as assembly references (it opens them in a window). `sw_run` names the document it ran on; `sw_status` marks the target
  and lists hidden documents.
- **Scripts:** full-class `sw_run` files get the `Jeannot` and interop usings (the `Sw` helpers were out of scope); error lines stay right.
- **Sketches:** rectangle sides in a fixed order and by name (`r.bottom|right|top|left`); horizontal/vertical between points;
  a relation SOLIDWORKS refuses is reported; default dimension spots no longer overlap; `close:false` keeps the sketch open
  (it was closed by the rebuild).
- **Checks:** `sw_check` reports DimXpert annotations without a feature, dangling model annotations, bare and duplicated
  DimXpert features; dangling annotations on every drawing sheet; interferences grouped by pair, largest first (`limit`).
  `sw_measure` and `sw_tree` work on drawings.
- **Saving:** drawing PDFs contain every sheet; a failed save says why (file open elsewhere, read-only, path too long, extension).
- **Status:** documentation index progress and time left (and a restart after a stale lock), knowledge counts, config source.
- **Logo:** Jeannot's logo in the window's title bar, on its taskbar button and on `jeannot.exe` (`assets/`, embedded in
  the exe; `tools/make-icon.ps1` rebuilds the icon from a new logo image).
- **Knowledge:** a learned recipe with the id of a shipped one now replaces it (it was never read). New recipes:
  drawing-reading, assembly-section-hatch, dimxpert-scheme-entity-select, dimxpert-gtol-api-limits,
  dimxpert-drawing-frames-iram, toolbox-parts-from-master, iram-title-block. New guides: localized-ui, tolanalyst.
  The example config is valid JSON again (tested).
- **Progress window:** taskbar button with the progress, never takes the focus, a normal window ("Always on top" in its
  menu: the ⋯ button or a right click anywhere; remembered), minimize/restore, dark
  compact design, sharp at any scaling. No tray icon. It waits for OK at the end and links to an HTML task report
  (`%LOCALAPPDATA%\jeannot\reports\`). `--progress-demo` shows it with sample data.
  A step after Stop resumes the same task; the time left keeps the agent's estimate until half the steps are timed.
  Resizable from any edge (the window drags its own edges); a line cut with an ellipsis shows whole on mouse over; a taller window shows the history, one group per
  step with its tool calls, notices and errors (a finished step without Jeannot tools is marked "outside SOLIDWORKS"). `sw_view` captures no longer hide it (`SaveBMP` renders off screen). Reports show the
  agent time between calls, keep a copy of the latest as `ultimo.html` / `latest.html`, and go to `%JEANNOT_REPORTS%` when set
  (the tests use it).
- **Files:** `close all` names the documents whose changes were discarded; `activate` says `[read-only]` and warns when
  a reference of a read-only assembly is writable.
## 0.2.0 — 2026-12-04
- Progress window (`sw_progress`): small always-on-top corner window that never takes the focus, with the task, current step,
  progress bar and time left (measured step times blended with the agent's estimate). Shows the running tool and dialog-guard
  events by itself. **Stop** makes the next call return `STOPPED` without running; **Teach** lets the user demonstrate an
  action by hand (journal marked and read for the agent; `teach=` lets the agent ask and wait); feedback link to the repository.
  Tray icon with the same actions. Config `"progress": "on" | "off"`, `"feedback_url"`. Test: `tests/progress.ps1`.
- Modal dialog guard: SOLIDWORKS dialogs that block an API call (e.g. "all documents must be saved") are answered after 3 s
  by a conservative policy (save all only inside the workspace, otherwise Cancel; lone OK acknowledged; progress windows left
  alone) and reported in the tool result. Reads task-dialog text through UI Automation. Config `"dialogs": "auto" | "off"`.

## 0.1.0 — 2026-12-04
First public version.
- MCP server (stdio) in a single C# 5 executable, no runtime dependencies besides Windows and SOLIDWORKS.
- Universal control: `sw_call` (any method/property by reflection), `sw_feature` (any FeatureData), `sw_sketch` (declarative), `sw_run` (C# with every installed interop), `sw_command` (UI commands and macros), `sw_addin` (list / load / unload add-ins: resolves title, ProgID or GUID to the DLL that `LoadAddIn` needs).
- Discovery: `sw_api_reflect`, `sw_inspect`, `sw_selection`, `sw_journal`.
- Knowledge: local index of every installed help file (API, user help, official tutorials) with `sw_docs_search/read/toc`; guides and verified recipes; `sw_learn` for user recipes.
- Self-checks: `sw_check`, `sw_measure`, `sw_view` (cropped, grid, `region` zoom on drawings), `sw_tree`.
- `sw_sketch` reports where the sketch axes point in the model and deletes its own sketch when it fails; selections by point (`at`) use document units and pick faces/edges/vertices by geometry.
- Verified recipes include Simulation (static study checked against beam theory) and DimXpert (auto scheme on a turned part, import into a drawing, Ⓜ frames that dangle).
- Command line: `--tool NAME JSON|@file`, `--run file.cs`, `--index [--force]`. Tests: `tests/protocol.ps1`, `tests/integration.ps1` (replays `examples/`).
- Release zip (`release.ps1`): `bin\jeannot.exe` + `knowledge/` + docs. Docs for users (`docs/agent-instructions.md`) and contributors (`CONTRIBUTING.md`, `CLAUDE.md`/`AGENTS.md`).
