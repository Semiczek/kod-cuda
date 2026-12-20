---
name: kod-cuda
description: "Find duplicate or similar source code in a local Windows project or compare two files or source trees. Use for code clone searches and targeted refactoring reviews, including Czech requests for podobný kód and duplicity ve zdrojácích."
---

# KodCUDA

On Windows x64, resolve `scripts/run.ps1` relative to this SKILL.md. It uses the installed .NET Framework 4.8 compiler to build the bundled scanner in a temporary directory, runs it and removes the executable. It never builds or executes code from the project being scanned. Set `$tool` to the resolved script path and run from the project directory.

~~~powershell
& $tool .\src --json --top 15
& $tool .\src\component.ts --against .\src --json
~~~

Use the narrowest source path that answers the request. The scanner reads supported source files, skips hidden entries and common dependency folders, and does not apply .gitignore. Avoid sensitive paths. Use `--no-cache` to disable storing or reading derived features, including when a task requires a read-only project review. The scanner sends no files to a service. Normal agent context may include returned paths and any excerpts opened for review.

Read `ok`, `engine`, `warning`, `cache.warning`, counts and `matches`. Report limitations if a root was skipped or no pairs could be compared. Paths in matches are relative to the corresponding input directory. For a single-file input use that file directly. Line ranges are one-based and inclusive. Inspect likely matches in context before drawing conclusions. Even identical sets of token triples can describe different behavior. Use literal search for short snippets.

Automatic selection uses CPU on battery and for small inputs. Explicit `--engine cuda` and `--verify` can wake a discrete GPU. Use verification when testing CUDA against CPU. Split oversized inputs into subdirectories and compare selected pairs with `--against`. Scans support up to 48,000 windows, 64 MiB total input and 1 MiB per file.

Use `--cs` or `--en` for localized messages and summarize results in the user's language. For inaccessible local files, a missing compiler or other execution limits, explain the constraint and use available text search where appropriate.
