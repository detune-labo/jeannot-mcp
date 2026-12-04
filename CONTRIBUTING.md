# Contributing

Thanks for helping Jeannot learn. Issues and pull requests are welcome in English or Spanish.

## Report a problem
Open an issue with:
- your SOLIDWORKS version and UI language;
- the MCP client you use;
- what you asked;
- the tool call and its output (copy the text; screenshots help).

Remove anything confidential from paths and model names.

## Contribute a recipe (the most useful contribution)
A recipe is a short Markdown file in `knowledge/recipes/` describing an API procedure that **you ran and verified** on SOLIDWORKS.
`sw_learn` writes one to `%LOCALAPPDATA%\jeannot\recipes\` for you. Clean it up and open a pull request.

Format:
```markdown
# <What it does, in one line>
Status: verified on SOLIDWORKS <year> (<version>). Keywords / ES: <Spanish keywords, for search in both languages>

## Verified code (C# 5, sw_run) or tool calls
...
## Traps
- what failed and why
## Sources
Installed help pages used (titles or doc ids)
```
Do not include models, company data or text copied from the SOLIDWORKS help: summarize it and cite the page title.

## Change the code
1. Read [CLAUDE.md](CLAUDE.md) (build, rules, layout).
2. `build.ps1`, then `tests\protocol.ps1` and, with SOLIDWORKS open, `tests\integration.ps1`.
3. Keep tool descriptions short; document details in `knowledge/guides/usage.md`.
4. Add a line to `CHANGELOG.md`.
