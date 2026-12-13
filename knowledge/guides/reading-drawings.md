# Reading drawings, images and PDFs before modeling
Keywords / ES: lectura de planos, interpretar un plano, leer cotas, plano escaneado, foto de un plano, croquis a mano, foto de una pieza, PDF, tercer diedro, pulgadas, supuestos, ambigüedades.
Most modeling mistakes come from misreading the source, not from SOLIDWORKS. The step-by-step method with `sw_image`
(views, crops, calibration, dimension table, chains) is recipe/drawing-reading; the tool is guide/usage 1c. This guide says
what to look for in each kind of source and when to stop and ask. Conventions being read: the drafting set
(guide/drafting-standards).

## First: what kind of source is it?
| Source | What it gives | Main risk | What to do |
|---|---|---|---|
| Production drawing (PDF from CAD, clean scan) | every size and tolerance | misreading which edges a dimension joins | recipe/drawing-reading as is |
| Photo of a drawing | the same, distorted | perspective: lengths measured in px are wrong away from the centre | read values only from the text; calibrate and measure locally, view by view; ask for a straight scan if it matters |
| Low-resolution image (web, thumbnail) | values hard to read | 3 vs 8, 1 vs 7, comma vs point, a recess read as a boss | crop and enlarge every view; a value that does not fit the chain is a misread |
| Hand sketch | intent and main sizes | not to scale; missing dimensions | never measure it for sizes; list every missing size and ask |
| Photo of a real part | shape only | no sizes at all; perspective | ask for measurements (or a reference object in the photo); state every size as an assumption |
| 3D view or rendering | shape and proportions | no reliable sizes | as above; proportions only to check the reading |
| Drawing of an assembly | parts and how they fit | part sizes are not there | model the parts from their own drawings; ask for them |

## The title block and notes first
Read them before the views: projection symbol (first or third angle), scale, units (mm, or inch: "in", decimal point, values
like 0.250), general tolerance (ISO 2768-m…), material and treatment, surface texture default, standard named (ISO, IRAM,
ASME), revision. A drawing to another standard is read with its own rules (guide/drafting-standards, "Which standard").
- **Third angle:** the view from the left is on the left, the top view on top. Reading a third-angle drawing as first
  angle mirrors the part: check the symbol, or check with an obvious feature which side a view must be on.
- **Inch drawings:** model in the drawing's units or convert exactly (25.4); keep the original values in the assumptions.
- **ASME drawings:** Rule #1 (envelope) applies to every size; basic dimensions are boxed like ISO TEDs.

## Reading sizes and tolerances
- A dimension with limits (Ø44,60/44,45) or a tolerance: model the **mean value** unless the design intent says otherwise
  (a fit modeled at nominal for a standard part, a stated rule of the user), and keep the tolerance for DimXpert or the
  drawing. Say which value was modeled.
- A fit class (Ø20 H7): look up the limits in ISO 286 (guide/drafting-tolerances) instead of guessing them.
- Undimensioned corners (fillets, chamfers): a general note may give them ("Radios no indicados R1"); otherwise they are
  assumptions to confirm.
- Not-to-scale values (underlined) and auxiliary dimensions (in parentheses) do not drive the model; they check it.
- Every size must close its chain and match what the image measures: a mismatch is a misread, not a rounding.

## Ambiguities: ask before modeling
- Make the table of segments and dimensions (recipe/drawing-reading step 7) and show it to the user with the doubtful
  items marked, before creating geometry. One confirmation costs less than remodeling.
- If the work must go on without an answer, take the most reasonable reading, model it, and **list it as an assumption**
  in the final report (guide/usage 1g). Never fill a missing size with an invented value without saying so.
- When the user points out one misread, redo the whole table from the enlarged image: there are usually more.

## After modeling: check against the source
Measure the model (`sw_measure`) on the dimensions of the source, compare the overall sizes and the chains, and look at
it next to the source views (`sw_view` in the same orientation). Any difference goes into the report.

## Sources
Method verified on the flange exercise (recipe/drawing-reading). Conventions: guide/drafting-standards and the drafting set.
