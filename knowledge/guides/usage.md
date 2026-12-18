# Using Jeannot — how an agent should drive SOLIDWORKS
Keywords / ES: uso de Jeannot, flujo de trabajo, aprender, recetas, ayuda, API, complementos, reglas de trabajo, supuestos, atajos, rosca cosmética, chaflán, enseñar a mano.

Jeannot does not hard-code operations. It gives four universal mechanisms: **read** every installed manual, **discover** the exact API,
**act** on any object, and **learn** from what works or from what the user does by hand. Use them in this loop.

## 1. The learning loop (for anything you have not done before)
1. **What is it / which options?** `sw_docs_search query="hole wizard counterbore" scope=ui` → `sw_docs_read id=dN section=...`
   The `ui` scope is the official user help (every command and PropertyManager). `tutorial` holds the official step-by-step lessons.
2. **Which API call?** `sw_docs_search query="hole wizard" scope=api` → read the method page (`section=syntax`, `parameters`, `remarks`)
   and, if there is one, the `..._Example_CSharp` page. `sw_docs_toc` browses the official tables of contents when you do not know
   the vocabulary (e.g. `node=api/sldworksapi`, `node=ui/sldworks`).
3. **Exact signature / enum values:** `sw_api_reflect name=IFeatureManager.HoleWizard5`, `name=swWzdGeneralHoleTypes_e`.
   Works for every installed module (Simulation `ICW*`, Routing, Motion, DimXpert, PDM, Document Manager…), even without help pages.
4. **Act** with the lightest tool that works:
   - `sw_sketch` for sketches (entities + relations + named dimensions in one call),
   - `sw_feature` for features that have a `*FeatureData` object (`CreateDefinition` types: patterns, fillets, sweeps, sheet metal…),
   - `sw_call` for any other method (`target=doc/FeatureManager method=FeatureExtrusion3 args={...}`); missing arguments default to
     0/false/"" and are listed, so pass only what matters; `args` may also be a list in parameter order (`[0]`).
     Types `sw_feature` cannot create are made by an Insert method, e.g. a chamfer: `method=InsertFeatureChamfer
     select=[{"edge":"circle","diameter":"42mm","all":true}] args={Options:0, ChamferType:'swChamferAngleDistance',
     Width:'1mm', Angle:'45deg'}`; a cosmetic thread: `InsertCosmeticThread3` with its start edge selected
     (`args={Standard:-2, Diameter:'<minor Ø>', EndType:0, Depth:'9.6mm', Note:'M42x1,5-6g'}`),
   - `sw_run` (C# 5) for loops, geometry math or many calls at once.
5. **Verify:** `sw_check` (errors, under/over-defined sketches, DimXpert problems, unfolding, interferences grouped by pair of
   components, dangling annotations on every drawing sheet), `sw_view`
   (`view=grid` = iso + front + top + right in one image), `sw_measure` (mass, box), `sw_inspect` (live values of any object).
6. **Learn:** once it works, `sw_learn` a recipe: purpose, the tested call/code, traps, and the doc ids you used.
   Next time `sw_docs_search scope=recipe` finds it first.

Add-ins (Simulation, Flow, Routing, CAM, Costing, Toolbox, TolAnalyst, Design Checker…) are often installed but **off**, and their API
returns nothing until loaded: `sw_addin` lists them, `sw_addin load=...` turns one on and says what happened. Never conclude
"not installed" before checking `sw_addin`. States: `[on]` = loaded, SOLIDWORKS returns its add-in object; `[dll]` = its DLL is in
memory but there is no object (loaded without an API, or unloaded during this session); `[off]`. "(starts with SOLIDWORKS)" marks
the ones loaded at every start; `startup:true|false` changes that (per user, HKCU): only when the user asks for it, since many users
want add-ins off by default. For a task, `load` is enough: it lasts until SOLIDWORKS closes. In scripts `Sw.AddIn(swApp, "<title>")`
returns the add-in object, if it has one.
Some add-ins have no add-in object and are driven through the document instead: **SOLIDWORKS Motion** (load it, then
`doc.Extension.GetMotionStudyManager()` → `IMotionStudyManager`, interop `swmotionstudy`), **SOLIDWORKS MBD** (built in,
listed as `[?]` because its state cannot be read: `load` it when needed). Add-ins registered under a class name only are
listed with their DLL, e.g. `FuncFeatApp Class (sldfuncfeat.dll)`.
Parameters: numbers may be sent as text (`"0.05"`): Jeannot converts them by the tool's schema, and bare numbers are in
document units (give a unit, `"0.05mm"`, to be explicit). A parameter a tool does not read is reported in a `warning: … has
no parameter …` line with the list of the ones it has: fix the call instead of assuming it was used.

If an add-in the user expects is missing from the list, ask the user for a screenshot of Tools > Add-Ins (Herramientas >
Complementos) and compare before concluding anything: some add-ins register in ways `sw_addin` may not read yet (report it as a
Jeannot bug).

If no API is found: `sw_journal mark=true`, ask the user to do it once in SOLIDWORKS, then `sw_journal since_mark=true` shows the
API calls SOLIDWORKS recorded. A recorded macro saved as `.swb` can be read with `sw_journal macro=path`. `sw_command` opens any UI
command (its PropertyManager waits for the user) or runs a macro.

## 1b. Keep the user informed: `sw_progress`
The user sees a small window in the corner of the screen. For any job of more than a couple of calls:
- start: `sw_progress {"task":"Weldment frame T3","total":9,"eta_s":1800}` (`eta_s` = your estimate for the whole task, optional;
  the window blends it with the measured step times);
- each step: `sw_progress {"step":4,"text":"Gussets and end caps"}` (text in the user's language, one short line);
- end: `sw_progress {"done":true}`.
**One task per user request:** start it when the user asks for something and send `done` only when you answer them, with
the work outside SOLIDWORKS included (code, tests, reports) as steps. Several tasks for one request mean several reports the
user has to find; work after `done` is in none.
Between those calls the window also shows the tool that is running and any dialog the guard answered.
The window has a taskbar button (with the progress in it) and never takes the focus. It is a normal window (it comes to the
front when a task starts, then other windows may cover it; "Always on top" in its menu (the ⋯ button in its title bar, or a right click anywhere on it) keeps it above). The user
can minimize and restore it, resize it from any edge (a line cut with "…" shows whole on mouse over), and make it taller (or use its
right-click menu) to see the **history**: each step (newest first) with the Jeannot tool calls, notices and errors
that came during it. The window and the report only see Jeannot: work done with other tools (editing files, building,
tests, git) shows only through the steps you announce, and a finished step without Jeannot tools is marked "outside
SOLIDWORKS". So announce that work as steps too. `sw_view` captures never
hide it. At the end it waits for the user's **OK** (it never closes by itself: they may be away) and links to the
**task report**, an HTML page under `%LOCALAPPDATA%\jeannot\reports\` (the latest also as `ultimo.html` / `latest.html`)
with the steps and their times, time in tools and agent time between calls, every tool call, errors, answered dialogs,
demonstrations and recipes learned. `done` returns the report path: give it to the user in your summary.
`jeannot.exe --progress-demo` shows the window with sample data.

**Stop.** If a call answers `STOPPED: …`, the user pressed Stop: that call did not run. Do not retry; tell the user what is done
and what is left, and ask how to continue. Stop is only read between calls, so a running SOLIDWORKS operation is never cut.
If the user says to go on, call `sw_progress` with the next `step` (no `task`): the same task resumes, with its log and timing.

**Teach.** `sw_progress {"teach":"Make the counterbore hole on the top face"}` marks the journal, shows the request with a
note box and Done / I can't buttons, and **waits** until the user answers. The user has 20 s (`teach_start_s`) to react
(type in the window, click it, select something or open a command in SOLIDWORKS); then the wait goes on up to 600 s
(`teach_wait_s`). With no answer, or "I can't", the request goes to the **corrections by hand** and the task goes on. It returns the API
calls SOLIDWORKS recorded and the user's note: reproduce them, verify, and `sw_learn` a recipe. The user can also press
**Teach** on their own; their demonstration then arrives as a `[teach]` block appended to your next tool result. The journal is
written in blocks: if nothing was recorded, ask for a recorded macro (`sw_journal macro=`). Some edits are never recorded
(a DimXpert datum's leader type, set in its PropertyManager): there the demonstration is the whole fix, not something to reproduce.

**Corrections by hand.** What Jeannot cannot finish alone is listed at the top of the task report and in the answer to
`done`: a teach request nobody answered, dimensions `sw_drawing` found no free place for, and anything you add with
`sw_progress {"manual":"…"}` (for example a datum that should sit on its dimension). Name them in your final summary: a person
has to check or make them.

## 1c. Reading a drawing from an image or PDF: `sw_image`
Before modeling from a picture or a PDF, read it with `sw_image` (it does not need SOLIDWORKS), following recipe/drawing-reading:
1. `action=grid` on the whole image: a labelled px grid, to find each view and dimension.
2. `action=crop region=[x1,y1,x2,y2]` (px of the full image) for each view: enlarged with bicubic interpolation (up to 1600 px).
   Add `grid=true` to read coordinates inside the crop. Read dimensions only from crops, never from the thumbnail.
3. `action=calibrate points=[[x1,y1],[x2,y2]] mm=<real distance>` on a safe dimension (overall length, a Ø): the px/mm is kept
   per image (per page for PDFs).
4. `action=measure points=[[x,y],…]` gives each segment in mm (and dx, dy): every dimension you read must match what you measure.

PDF: `page=N` (from 1). Pages are rendered by Windows at 3000 px wide; coordinates are px of that page. Until you calibrate, the
scale is **mm on the paper** (the paper size is recognized: A4, A3…), so multiply by the drawing scale, or calibrate on a dimension.
`action=info` gives the size, the pages and the scale in use.

## 1d. DimXpert on a part: `sw_dimxpert`
The order matters (recipe/dimxpert-gtol-api-limits); each action ends with the DimXpert check (dangling, duplicated, bare):
1. `action=clean`: deletes every DimXpert annotation and feature, and saves the part (a part never saved inside the workspace
   must be saved before the next step).
2. `action=defaults flatness=0.02 perpendicularity=0.08 position=0.1 runout=0.14 distance=0.1 diameter=0.1` (document
   units): the values the scheme gives its frames and dimensions. Frames are **born** with these values: by API they cannot
   be edited afterwards without dangling. The scheme also adds Ⓜ to frames of features of size and to their datum references
   (`mmc`) and to positions (`position_mmc`): give `mmc=false` / `position_mmc=false` unless the drawing asks for Ⓜ (if it
   asks for Ⓜ on positions only: `mmc=false position_mmc=true`). Runout and other frames refer to the scheme's datums in
   the order of its `select` (primary, secondary): a frame that must refer to another datum is left to the user (teach).
3. `action=datum label=A select=[{"face":"plane","normal":"-Z","largest":true}]`, then B, C… on planes or features of size.
   Datums the scheme needs are also created by it on the selected faces.
4. `action=scheme type=turned|prismatic tolerance=geometric|plusminus pattern=polar|linear select=[primary, secondary…]`:
   on turned parts the primary is a plane and the secondary a cylinder. Counterbores, countersinks and compound holes are
   left out (`compound:true` keeps them); add their sizes with step 5. A second scheme is refused (it duplicates features):
   `clean` first.
5. `action=size dims=[{"nominal":44.525,"limits":[44.45,44.6]},{"name":"Diámetro3@","dev":[-0.268,-0.032],"style":"bilateral"}]`:
   tolerances on the scheme's dimensions (`style` limit by default; decimals from the numbers given). With `select` it first
   adds a size dimension to that feature; `action=location select=[plane, plane]` adds a distance between two parallel planes.
6. `action=list`: every annotation with its feature (and where its faces are: `X a..b Y c..d Z e..f`), value, limits or
   frame, and DANGLING marks. Two features of one size (a hub split by a groove gives two Ø40, each with its own runout)
   are told apart by where they are: delete the frame the drawing does not ask for (step 7, `name`). The scheme can put Ⓜ
   on a frame even with `mmc=false` (seen on a chamfered bore): `scheme` warns, and it stays as a correction by hand.
7. `action=delete items=[{"type":"CircularRunout","not_on":20.065},{"type":"DistanceBetween","nominal":5.7}]`: removes
   what the scheme made and the drawing does not ask for. `type` is part of the type `list` shows (language neutral),
   `nominal` a dimension's value, `on`/`not_on` the size of the feature it belongs to, `name` the start of its name.
   Nothing matching is refused (nothing deleted).
8. `action=views`: the part's annotation views, where each looks and the DimXpert annotations in it. A drawing view takes
   them only from the annotation view that looks as it does, so one in a view the drawing does not use (for example datum A
   in "top" when the drawing has front + section) never reaches the sheet. `views move=["A","Elemento de detalle3"] to="front"`
   moves them; `sw_drawing annotations` names what stayed out and gives that call.

A datum on a cylinder (its axis is the datum) must sit on its size dimension line (ISO 5459): DimXpert's leader type
"Dimension", which the API cannot set. `datum` and `scheme` name such datums with the exact `sw_progress teach=` request
for the user (recipe/dimxpert-datum-on-dimension).

Frames with other values or datums than the scheme's (e.g. position Ø0.14Ⓜ A CⓂ when the scheme made another) go on the
drawing: `sw_dimxpert` refuses `gtol` with that explanation.

## 1e. Toolbox standard parts: `sw_toolbox`
Reads the Toolbox database (`swbrowser.sldedb`, read-only) and the masters; the add-in does not need to be on.
1. `action=browse` lists the standards; `standard=ISO` its types; `query=4014` (or `query=bearing`) searches every standard.
2. `action=sizes standard=ISO part=4014`: the sizes (the first 80 and how many) and the values that come with a size
   (bore, OD, thickness…). Filter by them to find a size: `"Bore":25,"OD":47` lists each matching size with its values.
   ISO 15 bearings are named by dimension series + bore (`1025` = 25 x 47 x 12, the 6005), not by bearing number.
   With `size=` it also lists the choices for that size (length, thread length, display…) and every driving dimension.
3. `action=make standard=ISO part=4014 size=M8 Length=40` (choices by name, or under `options:{…}`): one file per type,
   `Toolbox\<type>.SLDPRT` in the workspace (`path=` for another), **one configuration per size**, named and described as
   Toolbox does. The first call copies the master (opened read-only, never saved) and removes the master's own
   configurations; the next ones add configurations to that copy. Each driving dimension is set only in its
   configuration, the part is rebuilt and checked before saving; `ToolboxPartType` = 0 (a normal part), properties
   Descripción / Norma (+ `material=`). `assembly=<open assembly>` also inserts it with that configuration.
   - A value the table does not have is refused with the valid ones (`Length 25 is not a choice for this size. Choices: 30…`).
     `custom:true` takes it anyway, as a **non-standard** size: its own configuration (name ending in "NS"), "(fuera de
     norma)" / "(non-standard)" in the description, and `NON-STANDARD` in the answer. Choices whose table values follow
     it (thread length) must then be given too.
   - **No default is ever taken**: every choice the size leaves open (thread length, thread display, finish, property
     class, cage…) is asked for at once, with its values and an `options` example to copy. Ask the user when the
     drawing or the brief does not say.
   - The description (`Descripción`) follows the SOLIDWORKS language: in Spanish, "Hexagon head bolt" becomes
     "Tornillo de cabeza hexagonal" (the answer shows the English one too); `description=` sets it by hand.
   - The master is taken from its exact folder (standard \ category \ type); a few types share a master kept elsewhere
     and it is then found by name, which the answer says.
   - Choices that switch features (bearing `Display` Simplified/Detailed, `Cage`) suppress or unsuppress them in that
     configuration only (`features on: …; off: …`). Toolbox conditions (`$IF$…$ENDIF$`) are evaluated.
   - SOLIDWORKS opens one document per file name: if another `<type>.SLDPRT` is open from elsewhere, close it first.
   - Bearing masters keep a "Clipboard" sketch that only holds counts: `sw_check` lists it apart ("not counted … from the
     Toolbox master"), not as a problem of the design; it comes
     from the master.

## 1e2. Assemblies: `sw_mate`
Place components with mates, by geometry, never where they happened to land.
1. **The base part is the only fixed component**: the first component inserted into an assembly (`sw_mate action=insert
   path=…`, or `sw_toolbox … assembly=`) stays fixed; every later one floats. `action=fix` / `float` change it;
   `list` warns when more than one component is fixed.
2. `action=add type=coincident|concentric|parallel|perpendicular|tangent|distance|angle a={…} b={…}`, each reference one of:
   - a face or edge by shape, in assembly coordinates: `{"face":"cylinder","diameter":8,"component":"Bolt-1"}`,
     `{"face":"plane","normal":"+X","offset":-17.35,"component":"Bolt-1"}` (several matches → the candidates are listed);
   - a component's base plane `{"plane":"top","component":"Bolt-1"}`, or an assembly plane `{"plane":"front"}`.
   `distance=` / `angle=` (degrees), `align=aligned|anti_aligned|closest`, `flip=true`, `name=` (give names that say
   the intent: "Nut axis", "Grip").
3. The answer gives the state of the components it moved (`fixed`, `fully defined`, `under-defined`). A part that must
   turn (a nut on a bolt, a shaft in a bearing) legitimately stays under-defined in that rotation.
4. A mate that over-defines the assembly is reported as `OVER-DEFINED by: mate X`, with the mates `in conflict`:
   remove it with `action=delete name=X` or change it. `action=list` shows every mate with its errors.
5. Check with `sw_check interference=true`: interferences between mated fasteners (a Toolbox nut's hole is modelled at
   the tap-drill size, so it overlaps the bolt along the thread) are listed apart as expected fastener interferences.

## 1f. Drawings: `sw_drawing`
**Orientation first:** `sw_status` (and `sw_measure`) say whether the model is Y up or Z up and where each standard
view looks (e.g. Z up: front +X, top +Z, right +Y). A drawing's "front" view shows the model along the front plane's
normal, and DimXpert annotations come only into the view that looks as their annotation view does: when
`action=annotations` leaves some out, it names the standard view that would take them.

Works on the target drawing. Sheet points are mm from the sheet's lower left corner; a view is placed by the centre of
its outline; model points are mm in the model's coordinates (mapped through the view). Views are named by the names
`list` reports, or by their number in it. Every placing action warns when views overlap or leave the sheet.
1. `action=new size=A3 scale=1:1 model=Brida.SLDPRT views=[{"view":"right","at":[270,170]}]`: drawing from the default
   template, ISO sheet format of that size (`format=din|bsi|…` or a `.slddrt` path; A4 is portrait), first angle
   (`projection=third` for ASME), decimal comma in frames (`comma:false` to keep the point), centre lines and marks added
   to new views (`centerlines:false`). Views are made with SOLIDWORKS' "automatically scale new drawing views" option off (restored
   afterwards), so they come at the scale asked for and where asked. View names: front, back, left, right, top, bottom, iso, trimetric, dimetric (the model's own
   standard views, whatever the template's orientation), or `standard` (three views). Hidden edges as IRAM draws them:
   dashed in orthographic views (named, standard and projected), removed in sections and axonometric views (iso,
   trimetric, dimetric); `hidden:true|false` on a view, `projected` or `section` overrides it.
2. `views` (more model views), `projected from=1 at=[x,y]` (the side gives the direction), `move view=2 at=[x,y]`
   (aligned views only move along their alignment), `scale view=2 scale=2:1` (or `sheet`; without view: the sheet),
   `list` (sheet, views with type, model, scale, centre, size, the model origin on the sheet, the direction the view
   looks along, annotation count).
3. `section from=1 through=[0,0,0] line=vertical|horizontal label=A at=[x,y]` (`flip:true`, `scale=`): the cutting line is
   drawn across the whole parent view through that model point. Conventions applied (guide/drafting-views-sections):
   the label reads CORTE A-A in a Spanish SOLIDWORKS (IRAM 4507); the cutting direction is set so the arrows point to the
   section in first angle (away from it in third); with `flip` given, or in `replace`, it only warns. In an assembly the
   **section scope** leaves whole what is not cut lengthwise: fasteners by default (Toolbox parts and parts with custom
   property `IsFastener=1`, which `sw_toolbox make` sets on bolts, nuts, washers, pins and keys; `fasteners:false` cuts them)
   and `exclude=["Eje","Chaveta"]` (top-level component names or parts of names), with auto hatching so adjacent parts differ
   (`autohatch:false`). Rolling elements (balls, rollers) are left unhatched: the bodies named in the part's property
   "Jeannot rolling bodies" (`sw_toolbox make` makes a bearing's races bodies of their own and names the rest), or any body
   holding 3 or more balls. `nohatch view=2 components=[...]` (or `all:true`) removes the hatch of a part that stays cut
   (each hatched face's component is found by geometry); a later scale change hatches it again.
4. `annotations` (all views, or `view=`): DimXpert annotations of the model (`source=model`: the model dimensions marked
   for the drawing), then `arrange` (SOLIDWORKS' auto arrange of each view's dimensions, `gap=` mm; then views the dimensions run into are
   moved 8 mm clear, never off the sheet, and the view's label goes below its dimensions, raising the row if the title block
   is in the way) and `centermarks`.
   - A DimXpert annotation only comes into a drawing view that looks at the part as its annotation view does. A
     section takes them only on **one side** of its parent: on a turned part (Brida), the section of the view along the
     axis placed to its **left** (first angle) brought 19 annotations and placed to its right none, although both
     sections report the same rotation. The result says how many of the model's came in and lists the annotation
     views and the drawing views: if a section got none, place it on the other side (or `flip:true`), or move them in the part to a view
     the sheet uses (`sw_dimxpert action=views`). Never draw a part's datums or frames on the drawing instead: they
     would have no link to the part and would not follow its changes.
   - Imported annotations only appear after the views are drawn again: the tool redraws before counting.
   - `section replace=1 label=A`: the view becomes a section looking the same way, in its place (the cutting line goes in
     a view at right angles, an existing one or one projected beside it); the view is deleted and the annotations are
     imported into the section (`annotations:false` to skip). Suggested when a view has several hidden dimensions.
   - **Never dimension what a view does not show (IRAM):** `annotations`, `edit` and `sw_check` flag dimensions on a
     face the view hides (`HIDDEN in 'view': Ø44.52`, `[on a hidden face]`): dimension those in a section that cuts them
     (or make one) and delete them from the view. Judged: cylinders seen from the side (by their silhouettes) and faces
     seen face-on; planes seen edge-on, chamfers, radii and model dimensions on sketch edges are not judged.
   - `dims=[44.525,86]` keeps only the dimensions of those values among the ones this import added (the rest are
     deleted; values not found are named); `basic:true` makes the added ones basic (theoretically exact, boxed).
   - A diameter dimension on a cosmetic thread shows the thread's callout (`M42x1,5-6g`) instead of Ø42 ± tolerance
     (`threads:false` to keep the value and leave the threads unimported).
   - **Annotations missing although a view looks the right way:** SOLIDWORKS leaves out what it classes as hidden
     features, and it does so with some faces in plain view (verified: the runout frames of a hub split by a thread
     undercut). `hidden_features:true` imports them too: then check with `sw_view` and delete (`edit do=delete`) the ones
     on geometry the view really does not show. Never draw the missing frame instead.
5. `axis view=2 edges=[[0,25,10],[0,25,-10]]`: a centre line between two drawn edges (e.g. the sides of a bore in a section).
6. **A part's datums and frames come from its DimXpert, imported** (`annotations`): the ones the API cannot make (a datum's
   leader "Dimension", frames the scheme does not make) are made by the user in the part (`sw_progress teach=`), never drawn
   on the drawing: a drawn one has no link to the part. `sw_check`, `annotations`, `arrange`, `datum` and `frame` flag every
   datum or frame drawn on a part's drawing. `datum`/`frame` below are for what has no model (an assembly's drawing):
   `datum view=2 label=A edge=[x,y,z]` or `dim=41.2`; `frame view=2 symbol=perpendicularity tol=0.08 diameter:true mmc:true
   datums=["A","C(M)"] dim=44.525 at=[x,y]`: drawing annotations attached to a drawn edge (a model point on it) or to the
   dimension of that value (picked on its own lines, the value checked; `nth` when several). A frame moved away from its
   dimension gets a leader. Symbols: flatness, straightness, circularity, cylindricity, perpendicularity, parallelism,
   angularity, position, concentricity, symmetry, runout, total_runout, line_profile, surface_profile. Cylinder
   silhouettes are not edges: attach to the dimension.
   A datum on a dimension (`datum dim=20.065 at=[x,y]`, the feature's axis or median plane is the datum, ISO 5459):
   its triangle rests on the extension line of the end nearest `at`, in line with the dimension line, and the box goes
   outside along that line (`at` only chooses the end and the distance). Moving the box afterwards leaves the triangle
   where it was: delete it and place it again. `annotations`, `arrange`, `datum` and `sw_check` warn of a datum triangle
   floating on a dimension, a box on the inner side, a DimXpert datum still on a cylinder's surface, and the same datum
   letter or frame twice (drawn on the drawing and imported from DimXpert), and any datum or frame drawn on a part's drawing
   (no link to the part). Check every datum zoomed in (`sw_view region`).
7. Assemblies: `bom view=1` (`kind=standard|material|weight|…` template) puts the parts list on the title block, as
   ISO 7573 / IRAM ask: as wide, header at the bottom, items numbered upwards (`at=` the table's top right instead, header
   on top); a second call replaces the list on the sheet; it lists the rows as read on the sheet; `balloons view=1` (one per part, numbered as the BOM; leaders on faces and a
   square layout by default, `layout=circle|top|bottom|left|right`, `edges:true`; it says when the BOM has parts
   the view does not show). SOLIDWORKS' defaults ballooned only the 3 fasteners of a 12-part section.
8. `title properties={"DrawnBy":"…","Revision":"A"}` fills the drawing's properties and lists every field of the title
   block with what it shows now ("(empty)" ones still need a value; "(of the model)" ones come from the part, e.g.
   Material). `note text="NOTAS:\n1. …" at=[25,62]`: a note on the sheet (general notes, top left corner in sheet mm);
   `width=60` breaks its lines at words so that it is at most 60 mm wide, numbered items keep their indent.
   `black`: every annotation in black, the sheet's notes included.
9. `edit`: what is already on the sheet, without scripts. Filters: `kind=dimension|frame|datum|note`, `match=` (part
   of the text as listed), `dim=` (a dimension's value), `view=`; the title block's own texts only with `format:true`.
   `do=list` (default) numbers them; `do=move at=[x,y]` or `by=[dx,dy]` (sheet mm), `do=delete`, `do=text text="…"`
   (a dimension then shows that text, `<DIM>` keeps the value; a note gets the new text), `do=basic`. One target:
   several matches fail with the numbered list, so add `nth=`, `all:true` or a narrower filter. Ends with the dangling
   check.
10. `sheet`: `do=list` (default; each sheet's views and own notes), `do=delete name=Hoja2` or `do=clear` (its views and
   notes; the sheet format stays). Without `confirm:true` it only says what would go; the only sheet is never deleted. Save with `sw_file save path=x.SLDDRW` and `path=x.pdf`; check with
   `sw_check` (dangling annotations on every sheet) and `sw_view region=[…]`.

## 1g. Working rules (what users expect from an agent)
- **Tools first.** Use the Jeannot tools (`sw_sketch`, `sw_feature`, `sw_mate`, `sw_drawing`…) and check each step. Long
  `sw_run` scripts only to repeat in series something already validated with the tools. When a tool falls short, say so
  (it is a Jeannot improvement to report) before falling back to a script.
- **No invented data.** Dimensions, tolerances, materials and standards come from the user or the source drawing. When a
  value is missing or ambiguous, ask; if work has to go on, take the most reasonable value and record it as an assumption.
- **Always report assumptions and shortcuts** at the end of every task, in a short explicit list (ES: supuestos, atajos), in
  the answer and in any written report, even when there are few. A shortcut is anything done differently from the proper way
  because the proper way did not work at first (a Fixed relation, a script instead of a tool, a drawn annotation instead of an
  imported one): say what and why, so the user can review it.
- **Report the material** of every part: designation, library material assigned, condition or treatment asked for
  (or "none given") and whether the library material represents it (guide/materials).
- **Verify before saying "it does not exist" or "it is not installed".** Check every way: `sw_addin`, the registry (including
  `HKLM\SOFTWARE\SolidWorks\Applications`), the installation folder, the help (`sw_docs_search scope=ui`), and if still unsure,
  ask the user for a screenshot (Tools > Add-Ins = Herramientas > Complementos).
- **Before asking the user to do something by hand,** check that the UI really offers it (help page, the command exists in
  that version and with that add-in), and say exactly where it is, in the user's UI language.
- **Review deliverables zoomed in**, not from a whole-sheet picture (guide/drafting-standards, "Before issuing").

## 2. Conventions
- **Units:** the API uses meters and radians. Every tool argument also accepts `"20mm"`, `"1.5in"`, `"30deg"`.
  `sw_sketch` takes bare numbers in the document units (or `units=mm|in`).
- **Planes:** `front`, `top`, `right` are the three base planes by position (any UI language, any template orientation).
  Check the template's orientation with `sw_view view=grid` before assuming "up".
- **Targets** (`sw_inspect`, `sw_call`): `app`, `doc`, `sel[:N]`, `feature:NAME`, `def:NAME` (feature data), `sketch:NAME`,
  `component:NAME`, `$saved`; add `/Member` to walk properties (`doc/Extension`, `feature:Fillet1/GetDefinition`).
  Returned COM objects are kept as `$last` (or `save=name`) for later calls.
- **Selections** (`select` in `sw_feature` / `sw_call`): `{"name":"Sketch1"}`, `{"type":"FACE","at":["10mm",0,"5mm"]}`,
  `{"ref":"$sel1"}`, `{"origin":true}`; each may carry `"mark"` (the API's selection mark: e.g. 1 = direction, 2 = mirror plane,
  4 = feature to pattern, 256 = body). `sw_selection` shows what the user picked, with the `SelectByID2` string for each item.
- **Selection by shape** (any UI language, no pick point): `{"face":"plane|cylinder|cone|sphere|torus|any"}` or
  `{"edge":"circle|line|any"}` with filters:
  - `diameter` (cylinders, spheres, circles);
  - `normal` (planes; signed: it points out of the material, `"+Z"` or `[x,y,z]`);
  - `axis` (cylinders, cones, circles, lines; no sense);
  - `offset` (planes: their coordinate along the normal axis, so z for `"+Z"` and for `"-Z"`);
  - `tol` (default 0.01 mm).

  Numbers are in document units; `"20mm"` style also works. When several match, the call fails and lists them (type, size,
  normal or axis, centre, area or length); choose with `near:[x,y,z]`, `largest`, `smallest`, `nth` (the listed order) or
  `all:true`. In an assembly add `"component":"Eje-1"`: the filters are then in assembly coordinates.
  E.g. the primary and secondary of a DimXpert scheme:
  `[{"face":"plane","normal":"-Z","largest":true},{"face":"cylinder","diameter":"20mm"}]`.
- **Target document:** the tools act on the document set by `sw_file new|open|activate`, as long as the document in front of
  SOLIDWORKS stays the one that was in front then; otherwise on the active document. `sw_status` marks the target with `*` and
  lists the documents loaded without a window (assembly references); `sw_file activate path=<title or file>` makes one of them
  the target, opening it in a window. `sw_run` ends its answer with `doc: <title>`.
- **Files:** saves only inside the configured workspace; configured read-only folders always open read-only. A drawing saved as
  `.pdf` exports every sheet. When a save fails, the answer says why (file open in another program, read-only, path too long…).
- **Scripts** (`sw_run`): a method body has `swApp`, `doc`, `P(x)` and the `Sw` helpers in scope. A file with a full class
  (`public static void Run(SldWorks swApp, ModelDoc2 doc, TextWriter output)`) gets the same usings (`Jeannot`, the interop
  namespaces); compile errors give the line in your file.

## 3. Habits that save tokens
- Search before reading; read one `section` instead of whole pages.
- Prefer `sw_sketch`/`sw_feature`/`sw_call` over writing C#. Put long scripts in a file and run them with `sw_run file=...`
  (compiled once, cached).
- `sw_check` reports only problems; call `sw_tree` only when you need the structure.
- One `sw_view view=grid` is cheaper than four screenshots.

## 4. Known traps (verified)
- Sketch inference snaps to existing model edges and can over-define a sketch; `sw_sketch` disables it while drawing. In `sw_run`
  wrap sketching in `using (new Sw.Quiet(swApp)) { ... }`.
- The last feature of a sheet-metal part is always the flat pattern: take a new sketch with `Sw.ActiveSketch(doc)` before closing it.
- `Body2.Name` silently ignores a name already used by a feature.
- `IModelDocExtension.GetWhatsWrong` returns true when it *ran*; use `GetWhatsWrongCount` to know whether there are errors.
- Design tables open Excel; if the installed Excel is unlicensed the table stays empty: use per-configuration values instead
  (`IDimension.SetSystemValue3` with `swSetValue_InSpecificConfigurations`). See recipe/configurations.
- Selections by point (`at`) take document units and pick the nearest face/edge/vertex of the part by geometry; give a point
  on the entity (not on the screen). For drawings and assemblies they fall back to `SelectByID2`.
- `sw_sketch face=[{"face":"plane","normal":"+Y","offset":"5.7mm"}]` sketches on a face chosen by shape (or `face=[x,y,z]`,
  a point on it).
- `sw_sketch` reports where the sketch axes point in the model ("sketch X = model +Y"): on the default Front plane the sketch
  X axis is not always the model X. A failed `sw_sketch` deletes the sketch it created; fix the input and call it again.
- `sw_sketch` references: `id`, `id.start|end|center`, `id.N`; a `rect`/`crect` has its sides in a fixed order, also by name:
  `r.bottom` (0), `r.right` (1), `r.top` (2), `r.left` (3). `horizontal`/`vertical` between two points become the
  points relation. A relation SOLIDWORKS refuses (wrong entities, already implied) is reported as a `warning:` line. Dimensions
  without `at` are placed outside the rectangle or off the measured line. `close:false` keeps the sketch open for the next call.
- `sw_file close` (or `all:true`) does not lose work silently: a document with a window and unsaved changes, or never
  saved, is refused (`NOT closed`) until it is saved or `discard:true` is given. Documents only rebuilt (loaded as an
  assembly's references, or read-only) close without it and are listed apart.
- DimXpert: use `sw_dimxpert` (section 1d). Before editing frames by API read recipe/dimxpert-gtol-api-limits,
  recipe/dimxpert-scheme-to-drawing and recipe/dimxpert-mmc-dangling; `sw_check` reports annotations without a feature,
  dangling frames, bare and duplicated DimXpert features.
- Localized SOLIDWORKS: feature, plane, view and material names are translated. See guide/localized-ui.
- Modal dialogs ("all documents must be saved", warnings, confirmations) block an API call until someone answers. Every
  tool that drives SOLIDWORKS runs under a dialog guard: a dialog still open after 3 s is answered and reported as a
  `[dialog] "title": text | buttons [...] → pressed "X"` line in the result. Policy: "save all" only if every open document
  is saved inside the workspace and none is read-only; otherwise Cancel; a lone OK is acknowledged; progress windows are
  left alone. When a line says the operation was cancelled, save the documents yourself (`sw_file save`) or change the
  approach, then retry. Config `"dialogs": "off"` disables the guard.

## 5. Optional parameters (accepted but not advertised, to keep the tool list short)
- `sw_docs_search`: `snippets=true` (a text snippet per hit). `sw_docs_read`: `max` (chars, default 6000). `sw_docs_toc`: `max` (entries).
- `sw_api_reflect`: `limit` (lines, default 60). `sw_inspect`: `as` (view as an interface), `methods=true`, `limit`.
- `sw_call`: `as` (interface). `sw_run`: `max` (output chars). `sw_command`: `module` (macro module).
- `sw_progress`: `teach_wait_s` (seconds to wait for the user, default 600), `teach_start_s` (seconds to react, default 20). `sw_mate`: `lock_rotation=true` (concentric).
- `sw_tree`: `limit`. `sw_check`: `limit` (interfering pairs listed, default 20). `sw_view`: `clean=false` keeps sketches/planes visible; on drawings `region=[x1,y1,x2,y2]` (sheet mm) zooms in to read details. `sw_journal`: `lines`, `raw=true`. `sw_learn`: `tags`.
