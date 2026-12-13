# Sheet metal design rules
Keywords / ES: chapa metálica, brida base, pliegue, radio de pliegue, factor K, desplegado, alivio, plegadora.
API recipe: recipe/sheet-metal. Commands and options: `sw_docs_search "base flange" scope=ui`; tutorial: `sw_docs_toc node=tutorial/otsheetmetal`.

## Rules of thumb (confirm with the fabricator's tooling chart — sources give slightly different numbers)
| Rule | Typical value | Source |
|---|---|---|
| Minimum flange length (from outside of bend) | ≥ 4·t (2.5–4·t depending on tooling) | [S1][S2] |
| Hole/slot edge to bend | ≥ 2.5·t + R (holes), more for slots | [S1][S3] |
| Hole edge to part edge | ≥ 2·t | [S2] |
| Inside bend radius | ≈ t for mild steel is a common default | common practice |
| Bend relief | width ≥ t, slightly deeper than the bend zone | common practice; SOLIDWORKS adds it automatically (relief ratio) |

## Modeling
- Model as sheet metal from the start (base flange, edge flange, miter flange, sketched bend), not as a shelled solid: only sheet-metal
  features know how to unfold [S4].
- One rolled/bent sheet is cheaper than several welded ones when it can be formed (fewer parts to position, tack and weld).
- Set thickness, bend radius and K-factor (or a gauge/bend table) once at the first feature; K ≈ 0.5 is a neutral default, real values
  depend on material and process.
- **Always check the flat pattern** (`sw_check unfold=true`): if it does not unfold, it cannot be cut from a blank.
- Cuts that must be made on the blank: use normal cuts.

## Sources
- [S1] The Fabricator, "Design tips for sheet metal bend relief, small holes, hole distortion near bends and minimum flange widths":
  https://www.thefabricator.com/article/bending/design-tips-for-sheet-metal-bend-relief-small-holes-hole-distortion-near-bends-and-minimum-flange-widths
- [S2] Protolabs, Sheet metal design guidelines: https://protolabs.com/services/sheet-metal-fabrication/design-guidelines
- [S3] University of Florida, EML2322L Sheet metal design: https://web.mae.ufl.edu/designlab/Lab%20Assignments/EML2322L%20Sheetmetal%20Design.pdf
- [S4] Installed user help (scope=ui): "Sheet Metal", "Base Flange/Tab", "Flat Pattern".
