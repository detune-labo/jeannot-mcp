# Routing (electrical conduit) by API: what works and the pipe-selection gap
Status: verified on SOLIDWORKS 2026 (34.0), Spanish UI, Routing add-in loaded, 06/12/2026. To be reviewed and completed when Jeannot adds Routing tools.
Keywords / ES: Routing, conductos eléctricos, caño, tubo, punto de conexión, ruta, recorrido, accesorio, biblioteca de diseño.

## Purpose
Know in advance how far the Routing API goes for electrical conduit, so an agent does not spend hours looking for a call that
does not exist. First check `sw_addin`: Routing is often installed but off (sldrtadd.dll).

## Works
- Fittings: copy a design-library conduit fitting into the workspace (e.g. `routing\conduit\pvc conduit--male terminal adapter.sldprt`;
  never save the original), `DeleteDesignTable`, keep/rename configurations, set dimensions per configuration including
  `Diameter@CPoint1-conduit`. Read its connection points with `ConnectionPointFeatureData`
  (RouteType, RouteSubType, RouteDiameter, Location, Direction).
- Conduit pipe part: copy `routing\conduit\pvcconduit.sldprt`; the per-configuration property `Pipe Identifier` is what makes it a pipe.
- Route: select the component's conduit connection point (`Component2.FeatureByName("CPoint1-conduit").Select2`) →
  `RouteManager.StartRoute("", "")` (creates the route sub-assembly `Conduit_1-<assembly>`) → `swApp.RunCommand(swCommands_PmOK)` →
  select the second connection point → `AddToRoute()` → `CreateRouteLine(...)` between the stub ends (returns null but DOES
  create the line, with automatic fillets) → `ExitRoute()` + `EditAssembly()`.

## Does not work (limitation)
- Started by API, the Route Properties PropertyManager is skipped (it goes straight to Auto Route). There is no API to choose
  the conduit/pipe part, its configuration or the bend radius: `GetRouteProperty()` returns null right after `StartRoute`;
  `IRoutingSettings` only exposes library paths; the HKCU values `Routing Conduit Name/Config` are ignored while SOLIDWORKS runs.
  Result: a route sketch without pipe parts.
- `SetRoutingUserPreferenceStringValue(swRoutingLibraryPath, "a;b")` is ignored.

## Alternatives
- Start the conduit route from the UI once (drag the fitting in, choose sub-type Conduit and the pipe): ask the user with
  `sw_progress teach=`, then continue by API adding lines.
- No Routing (or no need for a BOM of conduit lengths): model conduits as swept 3D sketches (recipe/conduit-3d-sketch-sweep).
