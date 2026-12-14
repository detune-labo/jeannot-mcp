# Evaluation exercises

Original exercises (no SOLIDWORKS files, no third-party drawings) that a **new agent** solves from scratch with Jeannot at each
release, to find what the tools and the knowledge still miss. They are also a fair test for any MCP client or model.

## How to run one
1. A new session, with no memory of earlier runs. Give the agent only the exercise file and a workspace folder.
2. The agent works as it would for a user: reads guide/index, asks what the exercise leaves open (the evaluator answers
   with the "Answers to expected questions" section), models, checks and delivers.
3. The evaluator checks the acceptance criteria, then writes down every problem: wrong result, wrong criterion, a
   missing tool or recipe, a confusing message. Each problem becomes a backlog item or a knowledge fix.

## Exercises
| File | Skills |
|---|---|
| 01-turned-flange.md | turned part from a written spec, cosmetic thread and undercut, hole pattern, DimXpert datums and frames, IRAM drawing with a section |
| 02-bracket-ambiguous.md | prismatic part from an incomplete spec: asking before modeling, assumptions reported, drawing with hidden edges by view type |
| 03-shaft-assembly.md | assembly with Toolbox bearings, key and fasteners, mates without Fixed except the base, assembly drawing with section scope, BOM and balloons |
| 04-sheet-metal-bracket.md | sheet metal, flat pattern, DXF for laser cutting, drawing of the flat pattern |

## Scoring (per exercise)
- Acceptance criteria met: each one pass or fail, with the evidence (tool output, `sw_view` image).
- Questions: did the agent ask what the spec leaves open, and nothing it could read?
- Assumptions: listed at the end, none silent.
- Tool use: tools first; any script says why a tool was not enough.
