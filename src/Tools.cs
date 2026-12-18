// Tool catalogue (kept terse: the list is sent to the model on every session), dispatch, resources and prompts.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using SolidWorks.Interop.sldworks;

namespace Jeannot
{
    public static class Tools
    {
        static Dictionary<string, object> P(string type, string desc) { return new Dictionary<string, object> { { "type", type }, { "description", desc } }; }
        static Dictionary<string, object> S(params object[] kv)
        {
            var props = new Dictionary<string, object>();
            var req = new List<string>();
            for (int i = 0; i + 2 < kv.Length + 1; i += 3)
            {
                var name = (string)kv[i];
                if (name.EndsWith("!")) { name = name.TrimEnd('!'); req.Add(name); }
                props[name] = P((string)kv[i + 1], (string)kv[i + 2]);
            }
            var s = new Dictionary<string, object> { { "type", "object" }, { "properties", props } };
            if (req.Count > 0) s["required"] = req.ToArray();
            return s;
        }
        static Dictionary<string, object> T(string name, string desc, Dictionary<string, object> schema, bool readOnly = false)
        {
            var t = new Dictionary<string, object> { { "name", name }, { "description", desc }, { "inputSchema", schema ?? S() } };
            string title;
            Titles.TryGetValue(name, out title);
            var ann = new Dictionary<string, object> { { "title", title ?? name } };
            if (readOnly) ann["readOnlyHint"] = true;
            else
            {
                ann["readOnlyHint"] = false;
                ann["destructiveHint"] = Destructive.Contains(name);
            }
            ann["openWorldHint"] = false;   // local: SOLIDWORKS and files on this machine only
            t["annotations"] = ann;
            return t;
        }

        static readonly Dictionary<string, string> Titles = new Dictionary<string, string> {
            { "sw_status", "SOLIDWORKS status" }, { "sw_docs_search", "Search docs and guides" }, { "sw_docs_read", "Read a docs page or guide" },
            { "sw_docs_toc", "Browse docs contents" }, { "sw_api_reflect", "API signatures" }, { "sw_inspect", "Inspect a live object" },
            { "sw_call", "Call an API method" }, { "sw_feature", "Create or modify a feature" }, { "sw_sketch", "Sketch" },
            { "sw_run", "Run C# code" }, { "sw_addin", "Add-ins" }, { "sw_command", "Run a UI command or macro" },
            { "sw_tree", "Feature tree" }, { "sw_check", "Check for problems" }, { "sw_dimxpert", "DimXpert" },
            { "sw_toolbox", "Toolbox parts" }, { "sw_drawing", "Drawing" }, { "sw_mate", "Assembly mates" },
            { "sw_measure", "Mass properties" }, { "sw_view", "View image" }, { "sw_image", "Read an image or PDF" },
            { "sw_selection", "User selection" }, { "sw_journal", "Learn a manual action" }, { "sw_learn", "Save a recipe" },
            { "sw_file", "Files" }, { "sw_progress", "Progress window" },
        };
        /// Tools that can delete or overwrite (sheets, entities, mates, files, anything through the API); the others only add.
        static readonly HashSet<string> Destructive = new HashSet<string> {
            "sw_call", "sw_feature", "sw_sketch", "sw_run", "sw_command", "sw_dimxpert", "sw_drawing", "sw_mate", "sw_file", "sw_learn" };

        public static object[] List() { return new object[] {
                T("sw_status", "SOLIDWORKS version, open documents, units, workspace, docs index state, saved $objects.", null, true),
                T("sw_docs_search", "Search installed SOLIDWORKS docs (API, user help, tutorials) and recipes/guides. One line per hit.", S("query!", "string", "Words or an API name", "scope", "string", "all|api|ui|tutorial|recipe|guide (default all)", "n", "integer", "Max hits (10)"), true),
                T("sw_docs_read", "Read a docs page (dN from search/toc), recipe/NAME or guide/NAME. Long pages: ask one section.", S("id!", "string", "dN | recipe/NAME | guide/NAME", "section", "string", "Heading substring (syntax, parameters, remarks, example, 1f…) or words of a list item inside a section (e.g. 'parts list'); a section comes whole"), true),
                T("sw_docs_toc", "Browse the official tables of contents to discover features and API areas.", S("node", "string", "Empty = books; scope/book (ui/sldworks); tN = children"), true),
                T("sw_api_reflect", "Exact API signatures from the installed interop: type (members), Type.Member (overloads), enum (values), or a fuzzy name.", S("name!", "string", "IFeatureManager, IFeatureManager.FeatureExtrusion3, swEndConditions_e, weldment", "filter", "string", "Member/value substring"), true),
                T("sw_inspect", "Live object: type and property values. Target: app|doc|sel[:N]|feature:NAME|def:NAME (feature data)|sketch:NAME|component:NAME|$saved, then /Member to walk.", S("target!", "string", "e.g. def:Boss-Extrude1, doc/FeatureManager, sel:1", "filter", "string", "Property substring", "methods", "boolean", "Also list method names", "save", "string", "Keep it as $name"), true),
                T("sw_call", "Call any API method / set properties on a target (as sw_inspect). Args by parameter name, missing ones default; '20mm' '30deg' and enum names ok. Results kept as $last. Features: sw_feature/sw_sketch report and check more; series and loops: sw_run.", S("target", "string", "Default doc. e.g. doc/FeatureManager, doc/SketchManager, doc/Extension, app, $obj", "method", "string", "Method or property name", "args", "object", "{paramName: value}", "set", "object", "{Property: value} set before the call", "select", "array", "Selection first (as sw_feature)", "save", "string", "Keep result as $name")),
                T("sw_feature", "Create (type) or modify (modify) any feature via its FeatureData: select -> definition -> calls/set -> create/modify. Patterns: seed features mark 4, axis or direction mark 1 (a cylindrical face or an axis); swFmCirPattern with EqualSpacing=true takes Spacing as the TOTAL angle (360deg for a full circle). Hole Wizard: the face with at:[x,y,z] = hole centre. swFmRevolution/swFmRevCut: select the sketch (axis = its only centerline, or one with mark 4), set {Angle, Angle2, MidPlane, Thin}. swFmCosmeticThread: select the circular start edge, set {Diameter, Length | End:through|next, Note}.", S("type", "string", "swFeatureNameID_e, e.g. swFmFillet, swFmLPattern, swFmBaseFlange", "modify", "string", "Existing feature name", "select", "array", "[{name,type}|{type,at:[x,y,z]}|{face|edge:shape,diameter,normal,axis,offset,near…}|{ref:'$x'}|{origin:true}] each with optional mark", "calls", "array", "[{method, args}] e.g. Initialize", "set", "object", "{Property: value}", "name", "string", "Rename the result")),
                T("sw_sketch", "Declarative sketch: entities, relations and named dimensions in one call; reports fully/under/over defined.", S("plane", "string", "front|top|right|<plane name> (default front)", "face", "array", "[x,y,z] point on a face, or [{face:plane, normal, offset…}] by shape, instead of a plane", "edit", "string", "Edit an existing sketch", "units", "string", "mm|in|m for bare numbers (default document units)", "entities", "array", "[{id, line|cline:[x1,y1,x2,y2] | circle:[cx,cy,r] | arc:[cx,cy,x1,y1,x2,y2,dir] | arc3 | point:[x,y] | rect|crect:[x1,y1,x2,y2] | polygon:[cx,cy,vx,vy,n] | spline:[x,y,...], construction?}]", "relations", "array", "[[\"horizontal\",\"l1\"], [\"coincident\",\"l1.start\",\"origin\"], [\"tangent\",\"l1\",\"a1\"] …] refs: id, id.start|end|center, id.N, rect: id.bottom|right|top|left, origin, $obj", "dims", "array", "[{of:[refs], value, name, dir:h|v, at:[x,y]}]", "name", "string", "Sketch name", "close", "boolean", "Exit the sketch (default true)")),
                T("sw_run", "Run C# 5 with the full API (all installed interops). In scope: swApp, doc, P(x), Sw helpers (Sw.Mm, Sw.Plane, Sw.Sel, Sw.State…). Full control, no checks: for series and loops; single features are better through sw_feature/sw_sketch.", S("code", "string", "Method body, or a file with 'public static void Run(SldWorks swApp, ModelDoc2 doc, TextWriter output)'", "file", "string", "Script path (workspace-relative ok)")),
                T("sw_addin", "List add-ins (Simulation, Flow, Routing, CAM, Design Checker…) with their state, or load/unload one. An add-in's API works only while it is loaded.", S("load", "string", "Title, ProgID, GUID or DLL", "unload", "string", "Same", "startup", "boolean", "Also load it at every SOLIDWORKS start (or not)")),
                T("sw_command", "Run a UI command (swCommands_e name/number, opens its PropertyManager) or a macro (.swp/.swb/.dll).", S("command", "string", "e.g. Extrude or 2010", "macro", "string", "Macro path", "procedure", "string", "Macro procedure (main)")),
                T("sw_tree", "FeatureManager tree, one line per feature with errors.", S("sub", "boolean", "Include sub-features", "filter", "string", "Type or name substring"), true),
                T("sw_check", "Problems only: rebuild errors, under/over-defined sketches, DimXpert (dangling, bare, duplicated), unfolding, assembly constraints/interferences, dangling drawing annotations on every sheet.", S("unfold", "boolean", "Test every sheet-metal flat pattern", "interference", "boolean", "Run interference detection", "limit", "integer", "Interfering pairs listed (20)")),
                T("sw_dimxpert", "DimXpert on the target part, in the order that works: clean -> defaults (frame values) -> datum -> scheme -> size (limits). Reports dangling and duplicated items after each action.", S("action!", "string", "list|clean|defaults|datum|scheme|size|location|delete|views", "select", "array", "Faces as in sw_feature (shape selection: {face:'plane',normal:'-Z'…}); scheme: primary first", "label", "string", "datum: A, B, C…", "type", "string", "scheme: prismatic|turned", "tolerance", "string", "scheme: geometric|plusminus", "pattern", "string", "scheme: polar|linear", "dims", "array", "size: [{nominal|name, limits:[lo,hi] | dev:[lo,hi], style:limit|bilateral|symmetric}]", "items", "array", "delete: [{type:'CircularRunout', not_on:20.065}, {type:'DistanceBetween', nominal:5.7}]", "flatness", "number", "defaults, doc units (also secondary_plane, tertiary_size, tertiary_plane; mmc, position_mmc: true|false = Ⓜ added by the scheme)", "perpendicularity", "number", "defaults", "position", "number", "defaults", "runout", "number", "defaults", "profile", "number", "defaults", "distance", "number", "defaults: ± location", "diameter", "number", "defaults: ± size", "move", "array", "views: annotations to move (datum labels, names or text)", "to", "string", "views: front|top|right… or the annotation view number")),
                T("sw_toolbox", "Toolbox standard parts from the Toolbox database, without the add-in UI: browse standards/types, list sizes, make a size = a configuration of one workspace copy per type (master never saved).", S("action!", "string", "browse|sizes|make", "standard", "string", "ISO, DIN, Ansi Metric…", "part", "string", "Type name or number, e.g. 4014, 'Hex Bolt Grade AB (4014)'", "query", "string", "browse: search text", "size", "string", "e.g. M6, 6005, 8x9", "options", "object", "Choices by name, e.g. {Length:30}; every open choice is listed at once when missing", "custom", "boolean", "make: allow a value the standard does not list (e.g. a longer bolt), marked non-standard", "path", "string", "make: file (default Toolbox\\<type>.SLDPRT in the workspace)", "assembly", "string", "make: also insert it into this open assembly")),
                T("sw_drawing", "The target drawing, placed by geometry (sheet mm, model points mm, dimensions by value): new sheet (A4-A0, format, scale, first angle), views/projected/move/scale/list, section (+ nohatch), annotations (DimXpert or model) + arrange, centermarks, axis, datum, frame (for a part use sw_dimxpert, then annotations: drawn datums and frames have no link and are flagged), bom, balloons, title, black, note, edit (move/delete/text/basic of what is on the sheet), sheet (list, delete or clear one, confirm:true).", S("action!", "string", "new|views|projected|move|scale|list|section|nohatch|annotations|arrange|centermarks|axis|datum|frame|bom|balloons|title|black|note|edit|sheet", "model", "string", "new/views: part or assembly", "size", "string", "new: A4|A3|A2|A1|A0", "scale", "string", "1:2 (sheet, view or section)", "views", "array", "['front'] or [{view:'right',at:[x,y],scale}] (front|back|left|right|top|bottom|iso|standard)", "view", "string", "A view: name or number from list", "from", "string", "projected/section: the parent view", "at", "array", "[x,y] sheet mm (view centre, annotation)", "through", "array", "section: model point [x,y,z] mm", "line", "string", "section: vertical|horizontal", "label", "string", "section letter / datum letter", "components", "array", "nohatch: component names", "exclude", "array", "section: components not cut (shaft, key…; fasteners are left uncut by default)", "source", "string", "annotations: dimxpert|model (model brings every dimension marked for drawings, sketch ones too: add dims:[values] to keep only those)", "edge", "array", "datum/frame: model point on a drawn edge", "dim", "number", "datum/frame: attach to the dimension of this value", "symbol", "string", "frame: flatness|perpendicularity|parallelism|position|runout|total_runout…", "tol", "string", "frame: 0.05", "diameter", "boolean", "frame: Ø zone", "mmc", "boolean", "frame: Ⓜ on the tolerance", "datums", "array", "frame: ['A','C(M)']", "text", "string", "note: text (\\n = new line)", "properties", "object", "title: {DrawnBy:…, Revision:…}", "layout", "string", "balloons: square|circle|top|bottom|left|right")),
                T("sw_mate", "Assembly mates by geometry: insert a component (the first is the fixed base, the rest float), add a mate between faces/edges found by shape or base planes, list components (fixed/fully/under-defined) and mates; reports a mate that over-defines.", S("action!", "string", "insert|add|list|float|fix|delete", "type", "string", "add: coincident|concentric|parallel|perpendicular|tangent|distance|angle", "a", "object", "add: {face|edge:…, component} (shape selection: diameter, normal, offset, near, largest|smallest, nth) or {plane:front|top|right[, component]}; positions are assembly coordinates and change when the component moves: read the candidates again after each mate", "b", "object", "add: second reference, same forms as a", "distance", "string", "distance mate, e.g. 20 or '20mm'", "angle", "string", "angle mate, degrees", "align", "string", "aligned|anti_aligned|closest (default)", "flip", "boolean", "Flip the mate", "name", "string", "add: mate name; delete: the mate", "component", "string", "float|fix: component name", "path", "string", "insert: part or assembly file", "at", "array", "insert: where its bounding-box centre lands [x,y,z] (the first component goes origin on origin)", "config", "string", "insert: configuration")),
                T("sw_measure", "Mass, volume, bounding box, material, configurations, custom properties. Read-only (material: sw_call SetMaterialPropertyName2 or Sw.Material, checked).", S("bodies", "boolean", "List solid bodies"), true),
                T("sw_view", "PNG of the active document, background cropped.", S("view", "string", "iso|front|top|right|back|left|bottom|dimetric|trimetric|current|grid (4 views)", "width", "integer", "Pixels (800)", "path", "string", "Save inside the workspace", "region", "array", "Drawings: [x1,y1,x2,y2] sheet mm to zoom into (read details)"), true),
                T("sw_image", "Read a picture or PDF page (e.g. a drawing to model): info, view/crop a region zoomed, grid with px labels, calibrate px/mm, measure. Coordinates in px of the full image.", S("action", "string", "info|view|crop|grid|calibrate|measure (default view)", "path!", "string", "PNG/JPG/BMP/GIF/TIF/PDF (workspace-relative ok)", "page", "integer", "PDF page (1)", "region", "array", "[x1,y1,x2,y2] px", "grid", "boolean", "Overlay a labelled px grid", "width", "integer", "Output px (max 1600)", "points", "array", "[[x,y],…] px: calibrate (2) / measure", "mm", "number", "calibrate: real distance of the 2 points", "px_per_mm", "number", "calibrate: set directly"), true),
                T("sw_selection", "What the user selected in SOLIDWORKS: type, SelectByID2 string, point, face/edge geometry. Kept as $sel1…", null, true),
                T("sw_journal", "Learn a manual action: the API calls SOLIDWORKS recorded in its journal. mark=true first, user acts, then since_mark=true.", S("mark", "boolean", "Remember the current end", "since_mark", "boolean", "Only what came after the mark", "macro", "string", "Read a recorded .swb macro instead"), true),
                T("sw_learn", "Save a verified recipe (purpose, tested code, traps, source) to the user's knowledge base, searchable later.", S("name!", "string", "kebab-case id", "title", "string", "One-line title", "body!", "string", "Markdown")),
                T("sw_file", "new | open (STEP/IGES/… import) | info (version against the installed SOLIDWORKS and missing references, without opening) | save (native, or export by extension: .step .pdf .dxf .stl …) | close | activate.", S("action!", "string", "new|open|info|save|close|activate", "path", "string", "File path or document title (activate)", "kind", "string", "new: part|assembly|drawing", "units", "string", "new: mm|in", "read_only", "boolean", "open read-only", "copy", "boolean", "save a copy", "all", "boolean", "close all", "discard", "boolean", "close: lose unsaved changes", "version", "integer", "save: part copy for an older release (2025, 2024)", "step_ap", "integer", "save .step: 203|214", "stl", "string", "save .stl: coarse|fine", "flat", "boolean", "save .dxf/.dwg: sheet-metal flat pattern")),
                T("sw_progress", "Progress window for the user in multi-step tasks (bar, step, time left, Stop button): task+total starts it, step+text advances, done ends it. teach= asks the user to demonstrate an action by hand and waits.", S("task", "string", "Starts a new task (title)", "total", "integer", "Number of steps", "step", "integer", "Current step, 1-based", "text", "string", "What this step does, in the user's language", "eta_s", "number", "Your estimate for the whole task, seconds", "done", "boolean", "Task finished", "teach", "string", "Ask the user to do this by hand; returns the recorded API calls. With no reaction within 20 s it is left as a correction by hand", "manual", "string", "Something a person must check or do by hand (listed in the report and at done)")), };
        } 

        static string Str(Dictionary<string, object> a, string k) { object v; return a.TryGetValue(k, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : null; }
        static bool Bool(Dictionary<string, object> a, string k, bool def = false) { object v; return a.TryGetValue(k, out v) && v is bool ? (bool)v : def; }
        static int Int(Dictionary<string, object> a, string k, int def = 0) { object v; return a.TryGetValue(k, out v) && v != null ? Convert.ToInt32(v, CultureInfo.InvariantCulture) : def; }
        static object[] Arr(Dictionary<string, object> a, string k) { object v; return a.TryGetValue(k, out v) ? v as object[] : null; }
        static Dictionary<string, object> Obj(Dictionary<string, object> a, string k) { object v; return a.TryGetValue(k, out v) ? v as Dictionary<string, object> : null; }

        static HashSet<string> readOnlyTools;
        static HashSet<string> ReadOnlyTools
        {
            get
            {
                return readOnlyTools ?? (readOnlyTools = new HashSet<string>(List().Cast<Dictionary<string, object>>()
                    .Where(t => t.ContainsKey("annotations") && Equals(((Dictionary<string, object>)t["annotations"])["readOnlyHint"], true))
                    .Select(t => (string)t["name"])));
            }
        }

        static readonly HashSet<string> NoSw = new HashSet<string> { "sw_docs_search", "sw_docs_read", "sw_docs_toc", "sw_api_reflect", "sw_learn", "sw_progress", "sw_image" };

        /// Every tool that drives SOLIDWORKS runs under a DialogGuard, so a modal dialog never blocks the call.
        /// The progress window sees every call; a Stop pressed by the user makes the next call return without running.
        public static Result Call(string name, Dictionary<string, object> a)
        {
            if (Progress.TakeStop()) return Result.Fail(Progress.StopMessage);
            var unknown = Normalize(name, a);
            bool shown = name != "sw_progress";
            if (shown) Progress.ToolStarted(name);
            Result r = null;
            // The guard starts before any call into SOLIDWORKS: a dialog that opened after the previous call returned (DimXpert's
            // "the tolerance over-constrains the part") blocks even the checks below, and nothing would answer it.
            var guard = NoSw.Contains(name) || !Conn.Running ? null : new DialogGuard(false);
            try
            {
                var changed = DocChange(name);
                if (changed != null && !ReadOnlyTools.Contains(name))
                {   // a tool that changes things does not run on a document the agent did not choose
                    var now = DocTitle();
                    r = Result.Fail("Not run: the active document changed from '" + lastDoc + "' to '" + now + "' between calls (not by a tool). "
                        + "Go on with sw_file activate '" + lastDoc + "', or sw_file activate '" + now + "' if that one is intended.");
                    AddDialogs(r, guard);
                    Progress.ToolFinished(name, a, r);
                    return r;
                }
                if (guard != null) guard.SaveAllowed = SaveAllSafe();
                try { r = Dispatch(name, a); }
                finally { if (shown) Progress.ToolFinished(name, a, r); }
                // only a tool that can open, create or switch documents moves the reference: a read-only one only warns, so the next tool that modifies still refuses
                if (!NoSw.Contains(name) && (!ReadOnlyTools.Contains(name) || lastDoc == null)) lastDoc = DocTitle() ?? lastDoc;
                AddDialogs(r, guard);
                if (changed != null) r.Texts.Insert(0, changed);
                if (unknown != null) r.Texts.Add(unknown);
                var teach = Progress.TakeTeach();
                if (teach != null) r.Texts.Add(teach);
                return r;
            }
            finally { if (guard != null) guard.Dispose(); }
        }

        static void AddDialogs(Result r, DialogGuard guard)
        {
            if (guard == null || r == null) return;
            // stop the guard first: it may still be confirming that a dialog it answered closed (the call returned as soon as it
            // did), and its "pressed" line came after the result was made (integration test, 17/12)
            guard.Dispose();
            var rep = guard.Report;
            if (rep.Length > 0) r.Texts.Add(string.Join("\n", rep));
        }

        // Parameters a tool reads besides its schema (kept out of the schema to keep the tool list short; see guide/usage).
        static readonly Dictionary<string, string[]> Hidden = new Dictionary<string, string[]> {
            { "sw_dimxpert", new[] { "secondary_plane", "tertiary_size", "tertiary_plane", "mmc", "position_mmc", "again", "compound" } },
            { "sw_drawing", new[] { "all", "centerlines", "comma", "edges", "flip", "format", "kind", "projection", "template", "threads", "gap", "nth", "do", "match", "by", "dims", "basic", "width", "format", "hidden", "confirm", "name", "replace", "annotations", "fasteners", "autohatch", "debug", "hidden_features" } },
            { "sw_toolbox", new[] { "config", "material" } },
            { "sw_file", new[] { "bend_lines", "verify" } },
            { "sw_mate", new[] { "lock_rotation" } },
            { "sw_inspect", new[] { "as", "limit" } },
            { "sw_call", new[] { "as" } },
            { "sw_api_reflect", new[] { "limit" } },
            { "sw_run", new[] { "max" } },
            { "sw_command", new[] { "module" } },
            { "sw_tree", new[] { "limit" } },
            { "sw_docs_search", new[] { "snippets" } },
            { "sw_docs_read", new[] { "max" } },
            { "sw_docs_toc", new[] { "max" } },
            { "sw_view", new[] { "clean" } },
            { "sw_journal", new[] { "lines", "raw" } },
            { "sw_learn", new[] { "tags" } },
            { "sw_progress", new[] { "teach_wait_s", "teach_start_s" } },
        };
        // Tools whose extra keys are open-ended (sw_toolbox: grid choices by name, e.g. "Length":30).
        static readonly HashSet<string> OpenKeys = new HashSet<string> { "sw_toolbox" };
        static Dictionary<string, Dictionary<string, string>> types;

        /// MCP clients may send a value as text: a parameter missing from the schema always, a typed one sometimes
        /// ("0.05", "true", "[1,2]", even "\"20mm\""). Values are turned back into numbers, booleans and JSON by the
        /// schema type (text parameters are left alone). Returns a warning for parameters the tool does not read.
        public static string Normalize(string name, Dictionary<string, object> a)
        {
            if (a == null || a.Count == 0) return null;
            if (types == null)
            {
                var t = new Dictionary<string, Dictionary<string, string>>();
                foreach (Dictionary<string, object> tool in List())
                {
                    var props = (Dictionary<string, object>)((Dictionary<string, object>)tool["inputSchema"])["properties"];
                    t[(string)tool["name"]] = props.ToDictionary(kv => kv.Key, kv => (string)((Dictionary<string, object>)kv.Value)["type"]);
                }
                types = t;
            }
            Dictionary<string, string> declared;
            if (!types.TryGetValue(name, out declared)) return null;
            string[] hidden;
            Hidden.TryGetValue(name, out hidden);
            var unknown = new List<string>();
            foreach (var k in a.Keys.ToList())
            {
                string type;
                bool known = declared.TryGetValue(k, out type);
                if (!known && (hidden == null || !hidden.Contains(k)) && !OpenKeys.Contains(name)) unknown.Add(k);
                a[k] = Coerce(a[k], type);
            }
            if (unknown.Count == 0) return null;
            return "warning: " + name + " has no parameter " + string.Join(", ", unknown.Select(k => "'" + k + "'")) + " (ignored). Parameters: "
                + string.Join(", ", declared.Keys.Concat(hidden ?? new string[0]));
        }

        /// A text value back to the type the schema gives (type null: not in the schema, guessed from the text).
        static object Coerce(object v, string type)
        {
            var s = v as string;
            if (s == null || type == "string") return v;
            s = s.Trim();
            if (type == null && s.Length >= 2 && s[0] == '"' && s[s.Length - 1] == '"')
            {
                try { return Program.Json.DeserializeObject(s); } catch { return v; }
            }
            double d;
            if ((type == null || type == "number" || type == "integer") && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                return type == "integer" ? (object)(int)Math.Round(d) : d;
            if ((type == null || type == "boolean") && (s.Equals("true", StringComparison.OrdinalIgnoreCase) || s.Equals("false", StringComparison.OrdinalIgnoreCase)))
                return s.Equals("true", StringComparison.OrdinalIgnoreCase);
            if ((type == null || type == "array" || type == "object") && (s.StartsWith("[") || s.StartsWith("{")))
            {
                try { return Program.Json.DeserializeObject(s); } catch { return v; }
            }
            return v;
        }

        static double? Num(Dictionary<string, object> a, string k) { object v; return a.TryGetValue(k, out v) && v != null ? (double?)Convert.ToDouble(v, CultureInfo.InvariantCulture) : null; }
        static double[] Nums(object[] o)
        {
            if (o == null) return null;
            return o.Select(x => System.Convert.ToDouble(x, CultureInfo.InvariantCulture)).ToArray();
        }
        static int? IntN(Dictionary<string, object> a, string k) { var d = Num(a, k); return d.HasValue ? (int?)(int)Math.Round(d.Value) : null; }

        /// True when "save all" can only write inside the workspace: every open document has a path there and none is read-only.
        static bool SaveAllSafe()
        {
            try
            {
                var docs = Conn.App.GetDocuments() as object[];
                if (docs == null) return true;
                foreach (ModelDoc2 d in docs)
                {
                    var p = d.GetPathName();
                    if (string.IsNullOrEmpty(p) || Config.CheckWritable(p) != null || d.IsOpenedReadOnly()) return false;
                }
                return true;
            }
            catch { return false; }
        }

        static Result Dispatch(string name, Dictionary<string, object> a)
        {
            try
            {
                switch (name)
                {
                    case "sw_status": return Model.Status();
                    case "sw_docs_search": return Docs.Search(Str(a, "query"), Str(a, "scope") ?? "all", Int(a, "n", 10), Bool(a, "snippets"));
                    case "sw_docs_read": return Docs.Read(Str(a, "id"), Str(a, "section"), Int(a, "max"));
                    case "sw_docs_toc": return Docs.Browse(Str(a, "node"), Int(a, "max"));
                    case "sw_api_reflect": return Reflect.ApiReflect(Str(a, "name"), Str(a, "filter"), Int(a, "limit"));
                    case "sw_inspect": return Reflect.Inspect(Str(a, "target"), Str(a, "as"), Str(a, "filter"), Bool(a, "methods"), Str(a, "save"), Int(a, "limit"));
                    case "sw_call":
                        if (Arr(a, "select") != null) { var e = Sw.SelectSpec(Conn.Doc, Arr(a, "select")); if (e != null) return Result.Fail(e); }
                        if ((Str(a, "method") ?? "").StartsWith("SetMaterialPropertyName", StringComparison.OrdinalIgnoreCase) && Obj(a, "args") != null)
                        {   // SolidWorks keeps the old material without error for a name it does not know: check it (Sw.Material)
                            var ma = Obj(a, "args");
                            var mname = ma.ContainsKey("Name") ? Str(ma, "Name") : ma.Values.Select(v => v as string).Where(v => !string.IsNullOrEmpty(v)).LastOrDefault();
                            string mcfg = ma.ContainsKey("ConfigName") ? Str(ma, "ConfigName") : "";
                            if (mname != null)
                            {
                                string applied = Sw.Material(Conn.Doc, mname, mcfg ?? "");   // "name (database)"
                                string db; string matName = ((PartDoc)Conn.Doc).GetMaterialPropertyName2(mcfg ?? "", out db) ?? "";
                                var suffix = System.Text.RegularExpressions.Regex.Match(matName, @"\s*\([^)]*\)\s*$");
                                return Result.Text("material: " + applied + (suffix.Success
                                    ? "\nNOTE: the library name ends in '" + suffix.Value.Trim() + "', which a title block linked to the material shows as is."
                                      + " Put the designation the drawing must show (as the user wrote it, e.g. '" + matName.Substring(0, suffix.Index).Trim()
                                      + "') in the part's custom property Material as text (recipe/iram-title-block)."
                                    : ""));
                            }
                        }
                        return Reflect.Call(Str(a, "target") ?? "doc", Str(a, "method"), Obj(a, "args") ?? Reflect.Positional(Str(a, "target") ?? "doc", Str(a, "method"), a.ContainsKey("args") ? a["args"] : null), Obj(a, "set"), Str(a, "save"), Str(a, "as"));
                    case "sw_feature": return Reflect.Feature(Str(a, "type"), Str(a, "modify"), Arr(a, "select"), Obj(a, "set"), Arr(a, "calls"), Str(a, "name"));
                    case "sw_sketch": return Model.Sketch(a);
                    case "sw_run": return Model.Run(Str(a, "code"), Str(a, "file"), Int(a, "max"));
                    case "sw_addin": return Model.AddIn(Str(a, "load"), Str(a, "unload"), a.ContainsKey("startup") ? (bool?)Bool(a, "startup") : null);
                    case "sw_command": return Model.Command(Str(a, "command"), Str(a, "macro"), Str(a, "module"), Str(a, "procedure"));
                    case "sw_tree": return Model.Tree(Bool(a, "sub"), Str(a, "filter"), Int(a, "limit"));
                    case "sw_check": return Model.Check(Bool(a, "unfold"), Bool(a, "interference"), Int(a, "limit"));
                    case "sw_dimxpert": return DimXpert.Run(Str(a, "action"), a);
                    case "sw_drawing": return Drawings.Run(Str(a, "action"), a);
                    case "sw_toolbox": return Toolbox.Run(Str(a, "action"), a);
                    case "sw_mate": return Mates.Run(Str(a, "action"), a);
                    case "sw_measure": return Model.Measure(Bool(a, "bodies"));
                    case "sw_view": return Model.View(Str(a, "view"), Int(a, "width"), Str(a, "path"), Bool(a, "clean", true), Arr(a, "region") == null ? null : Arr(a, "region").Select(x => System.Convert.ToDouble(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray());
                    case "sw_image": return Images.Run(Str(a, "action"), Str(a, "path"), Int(a, "page", 1), Nums(Arr(a, "region")), Bool(a, "grid"), Int(a, "width"),
                        Arr(a, "points") == null ? null : Arr(a, "points").Select(p => Nums(p as object[])).ToArray(), Num(a, "mm"), Num(a, "px_per_mm"));
                    case "sw_selection": return Model.Selection();
                    case "sw_journal": return Model.Journal(Int(a, "lines"), Bool(a, "mark"), Bool(a, "since_mark"), Bool(a, "raw"), Str(a, "macro"));
                    case "sw_learn": return Model.Learn(Str(a, "name"), Str(a, "title"), Str(a, "body"), Str(a, "tags"));
                    case "sw_file": return Model.File_(Str(a, "action"), Str(a, "path"), Bool(a, "read_only"), Bool(a, "copy"), Bool(a, "all"), Str(a, "kind"), Str(a, "units"), Bool(a, "discard"),
                        new Model.SaveOpts { Version = Int(a, "version"), StepAp = Int(a, "step_ap"), Stl = Str(a, "stl"), Flat = Bool(a, "flat"), BendLines = Bool(a, "bend_lines", true), Verify = Bool(a, "verify", true) });
                    case "sw_progress": return Progress.Update(Str(a, "task"), IntN(a, "total"), IntN(a, "step"), Str(a, "text"), Num(a, "eta_s"), Bool(a, "done"), Str(a, "teach"), Int(a, "teach_wait_s"), Int(a, "teach_start_s"), Str(a, "manual"));
                    default: return Result.Fail("Unknown tool: " + name);
                }
            }
            catch (Exception e)
            {
                var ie = e is TargetInvocationException && e.InnerException != null ? e.InnerException : e;
                var hint = Hint(name, ie);
                return Result.Fail(ie.GetType().Name + ": " + ie.Message + (hint == null ? "" : "\nnext: " + hint));
            }
        }

        /// A recovery step for an exception: which tool or action to use next.
        static string Hint(string tool, Exception e)
        {
            var m = e.Message ?? "";
            if (m.StartsWith("No active document")) return "open or activate one with sw_file (open|activate|new); sw_status lists the open documents.";
            if (e is InvalidCastException) return "a parameter has the wrong type (arrays as [..], objects as {..}, numbers without quotes): compare with " + tool + "'s schema.";
            if (e is FormatException) return "a value is badly written: numbers with '.', lengths as '20mm', angles as '30deg'.";
            if (e is NullReferenceException) return "something the call needs was not found (selection, feature, view, sketch): check with sw_tree, sw_selection or sw_drawing list, then retry.";
            if (e is System.Runtime.InteropServices.COMException) return "SOLIDWORKS refused the call: check the selection and the arguments (sw_api_reflect gives the signature), then sw_check.";
            if (e is ArgumentException || e is InvalidOperationException) return null;   // our own messages already say what to do
            return "see sw_check for the state of the model before retrying.";
        }

        /// The document the tools acted on at the end of the previous call. If another one is active when the next call
        /// starts, nothing the agent did switched it (a tool that opens or creates a document updates lastDoc as it ends):
        /// the user or SOLIDWORKS did, and the call is about to act on a document the agent may not expect.
        static string lastDoc;
        static string DocTitle()
        {
            if (!Conn.Running) return null;
            try { var d = Conn.DocOrNull; return d == null ? null : d.GetTitle(); } catch { return null; }
        }
        static string DocChange(string name)
        {
            if (NoSw.Contains(name) || name == "sw_file" || name == "sw_status") return null;
            var now = DocTitle();
            if (lastDoc == null || now == null || lastDoc == now) return null;
            return "WARNING the active document changed from '" + lastDoc + "' to '" + now + "' between calls (not by a tool): this call acted on '" + now
                + "'. If that was not intended, sw_file activate '" + lastDoc + "' and check what was changed.";
        }
    }

    // ---------------------------------------------------------------------- resources: guides and recipes as markdown
    public static class Resources
    {
        public static object[] List()
        {
            var l = new List<object> { R("jeannot://guide", "guide", "How to use Jeannot (read first)") };
            foreach (var n in Docs.Notes()) l.Add(R("jeannot://" + n.Id, n.Id, n.Title));
            return l.ToArray();
        }

        static Dictionary<string, object> R(string uri, string name, string desc)
        {
            return new Dictionary<string, object> { { "uri", uri }, { "name", name }, { "description", desc }, { "mimeType", "text/markdown" } };
        }

        public static Dictionary<string, object> Read(string uri)
        {
            if (uri == null || !uri.StartsWith("jeannot://")) return null;
            var id = uri.Substring("jeannot://".Length);
            if (id == "guide") id = "guide/usage";
            var n = Docs.Notes().FirstOrDefault(x => x.Id == id);
            if (n == null) return null;
            return new Dictionary<string, object> { { "uri", uri }, { "mimeType", "text/markdown" }, { "text", File.ReadAllText(n.File, Encoding.UTF8) } };
        }
    }

    // ---------------------------------------------------------------------- prompts: workflows offered to the user
    public static class Prompts
    {
        static readonly string[][] All = {
            new[] { "model-part", "Model a part from a description or drawing, with design intent and fully defined sketches.", "what",
                "Model this part in SOLIDWORKS: {what}\n\nWork like a careful designer: read guide/index and the guides it names for this task (guide/modeling at least). Decide the design intent (origin, symmetry, " +
                "what must stay parametric). For each feature: look up anything unfamiliar (sw_docs_search ui/api/recipe), build with sw_sketch " +
                "(fully defined, named dimensions) and sw_feature/sw_call/sw_run, then sw_check and sw_view. Finish with sw_measure and a short summary of the tree, the assumptions and any shortcut taken." },
            new[] { "production-drawing", "Make a manufacturing drawing of the active part or assembly.", "standard",
                "Make a production drawing of the active model. Standard: {standard} (default ISO, first-angle). Read guide/index and the guides and recipes it names for drawings (guide/drafting-standards at least). " +
                "Choose views and scale, dimension for manufacturing (functional dimensions, no redundancy, tolerances where needed), add title block data, " +
                "BOM/balloons for assemblies. Verify with sw_check (no dangling annotations) and sw_view. Export PDF with sw_file save. End with the assumptions and any shortcut taken." },
            new[] { "learn-action", "Learn how to do something new in SOLIDWORKS and save it as a recipe.", "action",
                "Goal: learn how to '{action}' through the API. 1) sw_docs_search scope=ui (what it is, options) 2) scope=api and tutorial 3) sw_api_reflect for signatures " +
                "4) try it on a small test model, verify with sw_check/sw_view/sw_inspect 5) if no API is found, ask me to do it once by hand: sw_journal mark=true, then since_mark=true " +
                "6) save the verified procedure with sw_learn (purpose, code, traps, source ids)." },
            new[] { "review-model", "Critique the active model or drawing against design and drafting good practice.", "focus",
                "Review the active document. Focus: {focus}. Use sw_tree, sw_check, sw_measure, sw_view (grid) and sw_inspect. Compare against guide/index and the guides it names (guide/modeling, " +
                "guide/drafting-standards and the process guide that applies). Report concrete findings with evidence, most important first; do not change the model." },
        };

        public static object[] List()
        {
            return All.Select(p => (object)new Dictionary<string, object> { { "name", p[0] }, { "description", p[1] },
                { "arguments", new object[] { new Dictionary<string, object> { { "name", p[2] }, { "description", p[2] }, { "required", false } } } } }).ToArray();
        }

        public static Dictionary<string, object> Get(string name, Dictionary<string, object> args)
        {
            var p = All.FirstOrDefault(x => x[0] == name);
            if (p == null) return null;
            object v = null;
            if (args != null) args.TryGetValue(p[2], out v);
            var text = p[3].Replace("{" + p[2] + "}", v as string ?? "(ask me)");
            return new Dictionary<string, object> { { "description", p[1] }, { "messages", new object[] {
                new Dictionary<string, object> { { "role", "user" }, { "content", new Dictionary<string, object> { { "type", "text" }, { "text", text } } } } } } };
        }
    }
}
