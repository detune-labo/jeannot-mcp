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

## Tried through the API, none works
- `IDatumTag`, `IDimXpertDatum` (`Identifier` only) and `IDimXpertDimensionOption` have no leader-type member.
- After the manual edit, the API still reads the datum exactly as before: `GetAttachedEntityTypes = [2]` (face),
  `LeaderOrientation 3`, `Shoulder false`, no leaders. You cannot read whether it was done; check it on a drawing.
- `Annotation.SetAttachedEntities([face, displayDimension])` or `([displayDimension])` returns True and changes nothing.
- `DimXpertPart.InsertDatum` with the face and the dimension selected (`Annotation.Select3(true)`) creates a datum with a
  surface leader. With the dimension alone selected, it returns True and creates nothing.
- `InsertDatumTag2` with the dimension selected in the part creates a plain (non-DimXpert) unattached datum.
- The macro recorder and the journal record only `SelectByID2(..., "DATUMTAG", ...)`: PropertyManager edits are not recorded.

## Traps
- The face of an existing datum cannot take a second one: dialog "Esta operación ya ha sido definida como un dato indicativo".
- To read a recorded `.swp` without VBA tools: 7-Zip extracts the OLE streams. The module stream holds MS-OVBA compressed
  source after the p-code. Find the offset where decompression starts with `Attribute VB_Name`.
