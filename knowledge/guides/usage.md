# Using Jeannot — how an agent should drive SOLIDWORKS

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
     0/false/"" and are listed, so pass only what matters,
   - `sw_run` (C# 5) for loops, geometry math or many calls at once.
5. **Verify:** `sw_check` (errors, under/over-defined sketches, unfolding, interferences, dangling annotations), `sw_view`
   (`view=grid` = iso + front + top + right in one image), `sw_measure` (mass, box), `sw_inspect` (live values of any object).
6. **Learn:** once it works, `sw_learn` a recipe: purpose, the tested call/code, traps, and the doc ids you used.
   Next time `sw_docs_search scope=recipe` finds it first.

Add-ins (Simulation, Flow, Routing, CAM, Costing, Design Checker…) are often installed but **off**, and their API returns nothing until loaded:
`sw_addin` lists them, `sw_addin load=...` turns one on. Never conclude "not installed" before checking `sw_addin`.

If no API is found: `sw_journal mark=true`, ask the user to do it once in SOLIDWORKS, then `sw_journal since_mark=true` shows the
API calls SOLIDWORKS recorded. A recorded macro saved as `.swb` can be read with `sw_journal macro=path`. `sw_command` opens any UI
command (its PropertyManager waits for the user) or runs a macro.

## 1b. Keep the user informed: `sw_progress`
The user sees a small window in the corner of the screen. For any job of more than a couple of calls:
- start: `sw_progress {"task":"Weldment frame T3","total":9,"eta_s":1800}` (`eta_s` = your estimate for the whole task, optional;
  the window blends it with the measured step times);
- each step: `sw_progress {"step":4,"text":"Gussets and end caps"}` (text in the user's language, one short line);
- end: `sw_progress {"done":true}`.
Between those calls the window also shows the tool that is running and any dialog the guard answered.

**Stop.** If a call answers `STOPPED: …`, the user pressed Stop: that call did not run. Do not retry; tell the user what is done
and what is left, and ask how to continue. Stop is only read between calls, so a running SOLIDWORKS operation is never cut.

**Teach.** `sw_progress {"teach":"Make the counterbore hole on the top face"}` marks the journal, shows the request with a
note box and Done / I can't buttons, and **waits** (default 600 s, `teach_wait_s`) until the user answers. It returns the API
calls SOLIDWORKS recorded and the user's note: reproduce them, verify, and `sw_learn` a recipe. The user can also press
**Teach** on their own; their demonstration then arrives as a `[teach]` block appended to your next tool result. The journal is
written in blocks: if nothing was recorded, ask for a recorded macro (`sw_journal macro=`).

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
- **Files:** saves only inside the configured workspace; configured read-only folders always open read-only.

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
- `sw_sketch` reports where the sketch axes point in the model ("sketch X = model +Y"): on the default Front plane the sketch
  X axis is not always the model X. A failed `sw_sketch` deletes the sketch it created; fix the input and call it again.
- DimXpert: see recipe/dimxpert-scheme-to-drawing and recipe/dimxpert-mmc-dangling before editing frames.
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
- `sw_progress`: `teach_wait_s` (seconds to wait for the user, default 600).
- `sw_tree`: `limit`. `sw_view`: `clean=false` keeps sketches/planes visible; on drawings `region=[x1,y1,x2,y2]` (sheet mm) zooms in to read details. `sw_journal`: `lines`, `raw=true`. `sw_learn`: `tags`.
