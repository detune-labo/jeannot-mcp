# DimXpert auto scheme on turned parts: select the datum faces by geometry, not by coordinates
Status: verified on SOLIDWORKS 2026 (34.0). Keywords / ES: DimXpert, esquema automático, pieza torneada, selección de caras, eje, cubo, tapa.

## Purpose
A stable DimXpert scheme on parts of revolution (shafts, hubs, covers).

## Procedure
1. Find the faces by geometry. With the tools, a shape selection does it:
   `[{"face":"plane","normal":"-Z","largest":true},{"face":"cylinder","diameter":"20mm"}]`. In code, loop over
   `Body2.GetFaces()` and test `Surface.IsCylinder()` with `CylinderParams` (radius, axis), `IsPlane()` with `PlaneParams`,
   or `Face2.GetClosestPointOn(x, y, z)` at distance ≈ 0.
2. Select them with `Entity.Select4(append, selData)`, primary first:
   - the primary must be a PLANE;
   - the secondary must be a CYLINDER (a cone is refused; with two cylinders the scheme generates nothing).
3. Run the auto scheme (`DimXpertPart.AutoDimensionScheme`). Set the limits on the size dimensions afterwards.
4. Verify: save, close, reopen, then `sw_check` (it reports DimXpert annotations without a feature, dangling frames,
   bare and duplicated DimXpert features).

## Traps
- `SelectByID2` with coordinates in a part picks along the view ray and can take the wrong face.
- Deleted annotations leave DimXpert features behind that duplicate on the next run: prune them or start from a clean tree
  (`sw_check` lists them).
- `InsertSizeDimension` on the two planes of a keyway fails.
- Total runout and coaxiality frames are reliable only as drawing frames (see recipe/dimxpert-gtol-api-limits).
- With several documents open, make the part the target first: `sw_file activate path=<part>` (it also works for parts
  loaded only as assembly references); `sw_run` reports the document it ran on.
