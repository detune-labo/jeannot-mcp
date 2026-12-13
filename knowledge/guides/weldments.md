# Weldments (structural frames)
Keywords / ES: piezas soldadas, miembro estructural, perfil, recortar/extender, lista de cortes, cordón de soldadura, bastidor, estructura.
Commands: `sw_docs_search "structural member" scope=ui`; tutorial: `sw_docs_toc node=tutorial/otweldments`; API: `sw_api_reflect name=IFeatureManager.InsertStructuralWeldment5`, `IStructuralMemberGroup`.

## Workflow
1. Layout sketch (2D/3D) of the member centerlines — the skeleton carries the design intent (spans, heights).
2. Weldment feature, then structural members by group; all members of one group share a profile [S1].
3. Corner treatments and **trims in the part**, so the cut list shows real lengths [S2].
4. Gussets, end caps, foot plates, weld beads.
5. Cut list: identical bodies are grouped; same geometry with different material goes to separate folders [S2]. Weld beads are excluded.
6. Drawing: weldment cut-list table + balloons; detail drawings of each cut-list item if needed.

## Custom profiles
A profile is a library feature part (`.sldlfp`) with a sketch; configurations hold sizes. Copy an existing one, edit, save to your own
profile folder and point Tools > Options > File Locations > Weldment Profiles at it [S3].

## Welding symbols on drawings
ISO 2553 (arrow side / other side with the dashed identification line) vs AWS A2.4 (arrow side below the reference line):
state which system the drawing uses.

## Sources
- [S1] SOLIDWORKS Help, "Profiles and Cut Lists": https://help.solidworks.com/2025/english/solidworks/sldworks/c_profiles_cut_lists.htm
- [S2] SOLIDWORKS Help, "Weldment Cut List Tables" and "Inserting Weldment Cut List Tables in Drawings":
  https://help.solidworks.com/2024/English/SolidWorks/sldworks/c_Weldment_Cut_Lists.htm ·
  https://help.solidworks.com/2026/english/SolidWorks/sldworks/t_Inserting_Weldment_Cut_Lists_in_Drawings.htm
- [S3] Installed user help (scope=ui): "Weldment Profiles".
