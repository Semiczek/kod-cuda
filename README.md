# KodCUDA

**[Česky – instalace a návod](README.cs.md)** · **English** · [Download for Windows](https://github.com/Semiczek/kod-cuda/releases/tag/v1.1.0) · [JSPD Tech](https://jspdtech.cz/)

Find similar code before changing a shared feature. KodCUDA compares code blocks in one project or across two files or folders. Each match points to both files and their line ranges so you can check what would need to change in both places.

**Kód CUDA** najde podobné části zdrojového kódu a ukáže konkrétní soubory i řádky. Funguje samostatně ve Windows a jako plugin pro Codex. Menší úlohy zvládne procesor, pro velká porovnání lze využít grafiku NVIDIA.

## Use it in Codex

The [repository marketplace](.agents/plugins/marketplace.json) contains one plugin. With a recent Codex CLI on 64-bit Windows, run these two commands in PowerShell.

~~~powershell
codex plugin marketplace add Semiczek/kod-cuda --ref v1.1.0
codex plugin add kod-cuda@jspdtech
~~~

Open a new conversation and ask *“Find similar functions in the source folder. Show me which copies could cause inconsistent behavior if I update just one.”* The plugin offers a code search skill. It does not accelerate the hosted language model.

The plugin includes [reviewable source code](plugins/kod-cuda/skills/kod-cuda/scripts). It uses the Windows .NET Framework 4.8 compiler to build its scanner in a temporary directory on each invocation, then removes the executable. It never compiles your project. The CLI timing measurements below exclude the plugin build. See [privacy and cache controls](PRIVACY.md) before scanning sensitive projects.

## Use it without Codex

Download the [Windows ZIP](https://github.com/Semiczek/kod-cuda/releases/download/v1.1.0/KodCUDA-1.1.0-windows-x64.zip), extract it, and open PowerShell in its directory. The unsigned executable requires Windows x64 and .NET Framework 4.8. Replace the example paths with your own source folder or file.

To check the download before extraction, run `Get-FileHash .\KodCUDA-1.1.0-windows-x64.zip -Algorithm SHA256` and compare the hash with the matching line in [SHA256SUMS.txt](https://github.com/Semiczek/kod-cuda/releases/download/v1.1.0/SHA256SUMS.txt). The other line covers the plugin source ZIP.

~~~powershell
.\KodCUDA.exe --help --en
.\KodCUDA.exe C:\Projects\Example\src --top 10
.\KodCUDA.exe C:\Projects\Example\old --against C:\Projects\Example\new --json
.\KodCUDA.exe C:\Projects\Example\src --no-cache --min 75
~~~

| Option | Behavior |
| --- | --- |
| `--against PATH` | Compare across two inputs. The default compares non-overlapping windows within one input. |
| `--engine auto` | Use CPU on battery or for small scans. On AC with energy saver off, try CUDA at 25 million eligible pairs. Fall back to CPU with a warning if CUDA fails. |
| `--engine cpu`, `--engine cuda` | Force a backend. Explicit CUDA can wake a discrete GPU even on battery. |
| `--verify` | Run both backends and compare their candidate arrays before ranking. Requires a usable CUDA GPU and at least one pair. |
| `--no-cache`, `--cache-dir PATH` | Disable cache access or choose a separate private folder. |
| `--min 60`, `--top 12` | Minimum similarity (30–100) and maximum number of matches (1–100). |
| `--json` | Emit UTF-8 JSON with paths, line ranges, timings, skips, cache hits and warnings. Errors use exit code 1. |
| `--cs`, `--en` | Select Czech or English messages. By default the language follows Windows. |

The CUDA path uses an embedded [PTX kernel](plugins/kod-cuda/skills/kod-cuda/scripts/pairs.ptx) through the NVIDIA driver. It targets compute capability 7.5 or later with support for PTX 7.0. No CUDA Toolkit is required. The CPU path runs without an NVIDIA card.

## What changed in 1.1

Each scan re-reads eligible inputs, checks their content and reuses prepared features for unchanged files. New or modified content is processed again. Pairwise comparison and ranking always run. A repeated scan of 48 generated files reused all 48 without writing a new snapshot. A separate test changing one of three files with the same size and timestamp produced two cache hits and one miss.

Windows normally stores snapshots under `%LOCALAPPDATA%\KodCUDA\Cache\v2`. For a temporary Codex sandbox profile with a local Documents workspace, the fallback is `%USERPROFILE%\Documents\Codex\.kodcuda-cache\v2`. Each input root has a 64 MiB snapshot limit. The directory is pruned to 256 MiB on writes. Use the reported `cache.directory` to locate the active cache.

## Read the results

The scanner compares eight eligible lines at a time with a stride of three. It skips common imports, some comments and lines over 1,024 characters. It compares 1,024-bit summaries, keeps up to four candidates per row and computes a Dice score on token triples before suppressing overlapping results. It can miss matches. Even 100% similarity does not guarantee equivalent behavior.

The [input filters](plugins/kod-cuda/skills/kod-cuda/scripts/Sources.cs) cover C#, JS, TS, Python, Kotlin, C++, SQL, GDScript and other source formats. The scanner skips hidden entries, many dependency directories and files above 1 MiB. It does not apply .gitignore. Limits include 64 MiB of input, 48,000 windows, 200,000 entries and 500,000 unique tokens.

## Local measurements

Median wall time across three runs per backend, warm file cache, including process startup and JSON output. Measurements used an Intel Core i5-12450HX and a GeForce RTX 3050 Laptop 6 GB on AC. These results depend on the input, power state and machine.

| Dataset | Pairs | CPU | CUDA |
| --- | ---: | ---: | ---: |
| [15 Sonda source files](docs/times-sonda.csv) | 362,563 | 164 ms | 327 ms |
| [48 generated JavaScript files](docs/times-big.csv) | 74,878,296 | 967 ms | 346 ms |

The measurements illustrate why automatic mode uses the CPU for small inputs. They measure this scanner on these samples only.

## Build and test

The working tree includes fixes after v1.1.0. In this build, a file or subfolder nested inside the other input belongs to its own side of `--against`, in either argument order. The published v1.1.0 binaries and pinned plugin still need the nested path **first**. The build also shortens temporary cache filenames on long Windows paths.

Run these commands in PowerShell from the repository root. The CLI is written to `bin\KodCUDA.exe`.

~~~powershell
.\build.ps1
.\test.ps1
.\test-cache.ps1
~~~

With a supported GPU, append `-Cuda` to each test for an additional CPU/GPU check. To reproduce the large benchmark on AC, run `.\fixture.ps1 -Path .\samples` with a new directory, then `.\bench.ps1 -Path .\samples`.

[Windows checks](.github/workflows/windows.yml) build the CLI, run CPU and cache tests, compare CLI and plugin versions and exercise the source plugin on pull requests and pushes to `main`. GPU verification requires a separate run on NVIDIA hardware.

## Credits and terms

Created by [JSPD Tech](https://jspdtech.cz/). Free for personal and business use under the [Diriqo Attribution License](LICENSE). Keep the license with copies and mark modifications. Paid distribution requires visible [Diriqo](https://www.diriqo.com/) credit before purchase and in the product or its documentation. You can charge for code review services without selling the tool.

*Sláva Diriqo!* An optional Czech cheer, entirely up to you.
