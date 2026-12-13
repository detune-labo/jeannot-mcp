# Conduit and cable runs without Routing: 3D sketch with tangent bends + circular sweep, one body per run
Status: path geometry and sweep verified on SOLIDWORKS 2026 (34.0), Spanish UI, house electrical installation (60 runs, 183 cable bodies), 06/12/2026.
The definition by relations and dimensions (section "Fully defined") is the recommended method, not yet verified by script.
Keywords / ES: caño, conducto, cable, croquis 3D, barrido, perfil circular, curva, radio de curvatura, instalación eléctrica, sin Routing.

## Purpose
Model conduits and cables when the Routing add-in is not available (or a BOM of route lengths is not needed): each run is a
3D sketch polyline with tangent bends, swept with a circular profile (thin wall for conduit, solid for cable), kept as a
separate body. With Routing, see recipe/routing-conduit-api-limits.

## Path with bends (per corner P between unit directions d1 -> d2, bend radius R)
- The line ends at t1 = P - d1*R; arc to t2 = P + d2*R; arc centre c = t1 + d2*R; arc midpoint = c + unit(d1 - d2)*R.
- `SketchManager.Create3PointArc(t1, t2, mid)` sometimes yields the LONG arc: check `((SketchSegment)arc).GetLength()` ≈ πR/2;
  if not, delete it and use `CreateArc(c, t1, t2, +1)` (try -1 if still wrong).
- Before generating: each straight segment must be at least R long at each bent end (2R with bends at both ends).
- While scripting turn off `swInputDimValOnCreate` (restore it after), and use `EnableGraphicsUpdate = false`,
  `FeatureManager.EnableFeatureTree = false` for speed.

## Fully defined (design intent, no Fixed relations)
Do not define the path with Fixed (`sgFIXED`) relations: the sketch then says nothing about why the run is there, and it cannot
follow a change of the building or the boxes. Instead:
- Make the run start and end coincident with the reference geometry they connect (a point or axis of the box, outlet or
  fitting, or a reference point of the layout).
- Make each straight segment parallel to a principal direction (along X / Y / Z in the 3D sketch, or parallel to a reference
  plane) and dimension its length or its offset from a wall/floor plane with a named dimension.
- Bends: tangent arcs with one radius dimension each (or equal to the first).
- Check `((Sketch)sm.ActiveSketch).GetConstrainedStatus() == swFullyConstrained (3)` and `sw_check`.

## Sweep
Select the path sketch (mark 4 for the path of `InsertProtrusionSwept4`), then:
```csharp
fm.InsertProtrusionSwept4(false, false, 0, false, false, 0, 0,
  isThin, wall, 0, 1 /*thin inward*/, 0,
  false /*merge = false -> one body per run*/, true, true, 0, true,
  true /*circular profile*/, od, 0);
```
Name and colour each body: `Body2.Name`, `Body2.MaterialPropertyValues2 = {r, g, b, 1, 1, 0.5, 0.4, 0, 0}`.

## Traps
- Template planes may be reordered: choose planes by their normal (`RefPlane.Transform.ArrayData[6..8]`), not by name or order
  (the names are also translated: guide/localized-ui).
- Component placement: `Component2.Transform2` ArrayData[0..8] are rows = images of the local X, Y, Z axes, then the translation
  (m), then scale 1. Keep it right-handed.
- Route collisions are best solved in a planning pass before drawing (alternative orders or lanes), not by editing the sketches.
