# DimXpert: a datum on a cylinder must sit on its size dimension (leader type "Dimension"), and the API cannot set it
Status: verified on SOLIDWORKS 2026 (34.0), 10/12/2026. Keywords / ES: DimXpert, datum, referencia, directriz, tipo de directriz Cota, ISO 5459, eje, datum flotante.

## Symptom
A DimXpert datum created on a cylindrical face (a bore, a boss) comes into a drawing view or section with its triangle on
the face's outline or floating beside the part. It does not show that the datum is the cylinder's **axis**. ISO 5459 puts
the triangle of a feature-of-size datum in line with its size dimension line (the box outside, in line).

## Fix (by hand: it has no API)
In the DimXpertManager, edit the datum. Under **Leader** choose **Dimension** ("Cota" in a Spanish SOLIDWORKS), pick the
feature's DimXpert size dimension (for example Ø44.60/44.45), then OK. The drawing import is then correct, in every view.

Jeannot: `sw_dimxpert datum` and `scheme` name each datum on a cylinder and give the exact request. Ask the user with
`sw_progress teach="…"`. With no reaction within 20 s, the request goes to the task report as a correction by hand.

## How it must look on the drawing, and how to check it
The triangle rests on one extension line of the size dimension, in line with the dimension line; the box is outside,
along that line (verified on a flange: C below Ø44.60/44.45). On the drawing the done edit can be read: an imported DimXpert datum
with the leader "Dimension" has no attached entity (`GetAttachedEntityTypes` null); one still on the surface is attached to
the cylindrical face. `sw_check` on the drawing and `sw_drawing annotations` report the second case, a triangle floating on a
dimension line (off its extension lines), a box on the inner side, and a datum letter twice.
A datum imported before the edit keeps its old leader: delete it in the view and import again.

## Trap: a datum drawn on the drawing (`InsertDatumTag2` on a dimension) and its box moved
**Do not draw a part's datum on the drawing at all**: it has no link to the part and does not follow its changes. Make it in
DimXpert (leader "Dimension" by hand) and import it; `sw_check` flags drawn ones (0.3.1). What follows is about the look of
a drawn datum, for drawings with no model behind (an assembly's).
SOLIDWORKS puts the triangle at the end of the dimension nearest the point the dimension was picked at, and leaves it there
when the box is moved (`SetPosition2`) or when the dimension is moved later: the triangle then floats mid-dimension over
the arrow (found on a flange drawing, 11/12). The triangle lands exactly where the dimension was picked: 1 mm inside the end puts it across the extension line. And
when the dimension's arrows are outside, the outer arrow points at the triangle (an hourglass): set them inside
(`DisplayDimension.ArrowSide = swDimArrowsInside`). `sw_drawing datum dim= at=` picks the dimension exactly at the arrow's
tip of the end nearest `at`, sets outside arrows inside, and
moves the box only outwards along the dimension line (0.3.1).

## Tried through the API, none works
- `IDatumTag`, `IDimXpertDatum` (`Identifier` only) and `IDimXpertDimensionOption` have no leader-type member.
- After the manual edit, the API on the part still reads the datum exactly as before: `GetAttachedEntityTypes = [2]` (face),
  `LeaderOrientation 3`, `Shoulder false`, no leaders. Read it on a drawing instead (see above).
- `Annotation.SetAttachedEntities([face, displayDimension])` or `([displayDimension])` returns True and changes nothing.
- `DimXpertPart.InsertDatum` with the face and the dimension selected (`Annotation.Select3(true)`) creates a datum with a
  surface leader. With the dimension alone selected, it returns True and creates nothing.
- `InsertDatumTag2` with the dimension selected in the part creates a plain (non-DimXpert) unattached datum.
- The macro recorder and the journal record only `SelectByID2(..., "DATUMTAG", ...)`: PropertyManager edits are not recorded.

## Traps
- The face of an existing datum cannot take a second one: dialog "Esta operación ya ha sido definida como un dato indicativo".
- To read a recorded `.swp` without VBA tools: 7-Zip extracts the OLE streams. The module stream holds MS-OVBA compressed
  source after the p-code. Find the offset where decompression starts with `Attribute VB_Name`.
