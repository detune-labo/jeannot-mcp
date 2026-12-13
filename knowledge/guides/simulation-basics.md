# Simulation basics (SOLIDWORKS Simulation / SimulationXpress)
Keywords / ES: simulación, estudio estático, sujeción, cargas, presión, malla, tensión de von Mises, factor de seguridad, desplazamiento.
User help: `sw_docs_search "static study" scope=ui` (books ui/cworks, ui/cwbasics); tutorials `tutorial/cwonlinetutorial`, `tutorial/otsim*`.
API: load the add-in first (`sw_addin {"load":"Simulation"}`, or `Sw.AddIn(swApp, "Simulation")` in scripts) → `CwAddincallback.CosmosWorks` → `ActiveDoc` → `StudyManager`.
The complete verified flow (study, fixture, pressure, mesh, run, results) and its traps are in recipe/simulation-static.
It needs a license that includes Simulation.

## Method
1. Question first: what failure mode / stiffness requirement are you checking? Pick the study type (static, frequency, buckling, fatigue…).
2. Simplify the model (defeature small fillets/logos not in the load path) — keep a configuration for it.
3. Material with real properties; fixtures that represent the real support (over-constraining makes parts look stiffer).
4. Loads with real magnitudes and areas; check units.
5. Mesh, then refine where stresses concentrate; results that change a lot with refinement are not converged.
6. Read results critically: stress singularities at sharp re-entrant corners/point loads are not real; check displacements and reaction
   forces against hand calculations; factor of safety relative to the yield (ductile) or ultimate (brittle) strength.

## Sources
- Installed user help: "Simulation Fundamentals" (cwbasics), "SOLIDWORKS Simulation" (cworks); installed Simulation API help (cworksapi).
