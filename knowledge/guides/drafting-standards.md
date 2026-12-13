# Drafting standards: production drawings (start here)
Keywords / ES: planos, dibujo técnico, normas, IRAM, ISO, ASME, plano de fabricación, método de proyección, primer diedro, revisión del plano.
The drafting set: read this page, then the guide for the part of the drawing you are doing. Standards are paywalled: these
guides summarize widely published conventions; check the edition the school or company uses. Notas para Argentina: las
normas IRAM 45xx siguen en general a ISO; donde una guía no está segura de un valor IRAM, dice "seguir la plantilla".
SOLIDWORKS help: `sw_docs_search "model view" scope=ui`, tutorial `tutorial/otadvanceddrawings`.

| Guide | Covers |
|---|---|
| guide/drafting-sheets | sheet sizes, frame, title block, line types and widths, lettering, scales |
| guide/drafting-views-sections | projection, choice of views, hidden edges, detail/auxiliary/partial/broken views, sections and hatching |
| guide/drafting-dimensioning | dimensioning principles, layout, symbols |
| guide/drafting-tolerances | size tolerances, fits, general tolerances, geometrical tolerances and datums, DimXpert |
| guide/drafting-threads-finishes-welds | threads, surface texture, edges, treatments, general notes, welding symbols |
| guide/drafting-assemblies | assembly drawings, parts list, balloons |

Reading someone else's drawing before modeling: recipe/drawing-reading.

## Which standard
| Topic | ISO | IRAM (Argentina) | ASME (USA) |
|---|---|---|---|
| Projection | ISO 128-3, ISO 5456-2: first angle (E) default | IRAM 4501: first angle | Y14.3: third angle |
| Lines | ISO 128-2 | IRAM 4502 | Y14.2 |
| Lettering | ISO 3098 | IRAM 4503 | Y14.2 |
| Sheets | ISO 5457 | IRAM 4504 | Y14.1 |
| Scales | ISO 5455 | IRAM 4505 | Y14.1 |
| Sections, hatching | ISO 128-3 (was 128-40/44/50) | IRAM 4507, 4509 | Y14.3 |
| Title block | ISO 7200 | IRAM 4508 | Y14.1 |
| Dimensioning | ISO 129-1 | IRAM 4513 | Y14.5 |
| Tolerances, fits | ISO 286, ISO 2768, ISO 8015, ISO 14405 | (follows ISO) | Y14.5, ANSI B4.2 |
| Geometrical tolerances | ISO 1101, 5459, 2692 | (follows ISO) | Y14.5 |
| Threads | ISO 6410 | (follows ISO) | Y14.6 |
| Surface texture | ISO 1302 → ISO 21920-1 | (follows ISO) | Y14.36 |
| Welding symbols | ISO 2553 | (follows ISO) | AWS A2.4 |
| Parts list, balloons | ISO 7573, ISO 6433 | (follows ISO) | Y14.34 |

Use the standard the user names; by default ISO, and IRAM when the user or the template is Argentine. A drawing to ASME
reads differently (third angle, envelope rule, symbols): never mix the two on one sheet.

## Projection method
ISO first angle (method E) is the ISO and IRAM default; third angle (method A) is the US default. The projection symbol goes
in the title block. Details: guide/drafting-views-sections.

## Before issuing (review checklist)
- `sw_check` (no dangling annotations); every feature located and sized once; tolerances where the function needs them;
  material and treatment; title block complete; scale and projection symbol; BOM and balloons for assemblies; PDF export.
- No dimension on a hidden edge; hidden edges shown or omitted by view type (guide/drafting-views-sections).
- A part's datums and frames imported from its DimXpert, none drawn on the sheet (guide/drafting-tolerances).
- **Check every datum, frame and crowded dimension zoomed in** (`sw_view region=[…]` on the drawing, or `sw_image` crop on the
  PDF), never from a whole-sheet picture: datum triangle on the extension line or edge (in line with the dimension line when
  the datum is an axis, ISO 5459), box outside, frame leaders on the right feature, nothing overlapping.
- Report the assumptions: values read from an unclear source, tolerances or materials chosen without data (guide/usage 1g).

## Sources
Each guide of the set lists its own. Overview:
- ISO/TC 10 Technical product documentation catalogue: https://www.iso.org/committee/45986/x/catalogue/
- UTN FRH, normas IRAM de dibujo (4501 método, 4502 líneas, 4504 formatos, 4505 escalas, 4508 rótulo): https://frh.cvg.utn.edu.ar/mod/resource/view.php?id=73286
- UNSJ, acotación y escalas (IRAM 4513): https://sistemasycad.fi.unsj.edu.ar/wp-content/uploads/04-Unidad-IV-ACOTACIÓN-Y-ESCALAS.pdf ·
  cortes y secciones (IRAM 4507, 4509): https://sistemasycad.fi.unsj.edu.ar/wp-content/uploads/07-Unidad-VII-CORTES.pdf
