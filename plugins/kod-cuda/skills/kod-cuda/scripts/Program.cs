using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;

[assembly: System.Reflection.AssemblyTitle("KodCUDA")]
[assembly: System.Reflection.AssemblyVersion("1.1.0.0")]
[assembly: System.Reflection.AssemblyCompany("JSPD Tech · https://jspdtech.cz/")]

namespace KodCUDA {
    static class Program {
        // On the target notebook the CUDA startup cost dominated below about 20M pairs.
        const long CudaThreshold = 25000000;
        const string EnglishHelp = @"KodCUDA 1.1  |  Find similar source code on Windows x64

KodCUDA.exe <folder or file> [--against <folder or file>]
            [--engine auto|cpu|cuda] [--min 60] [--top 12] [--json] [--verify]
            [--no-cache | --cache-dir <folder>] [--en | --cs]

Scan one project or use --against to compare one input with another.
--min        Minimum similarity as a percentage (30 to 100).
--top        Maximum number of matches (1 to 100).
--engine     Auto can use CUDA on AC power for large scans.
--verify     Run both CUDA and CPU, then check their results.
--no-cache   Skip cache reads and writes for this scan.
--cache-dir  Store reusable file features in the specified local directory.
--json       Emit UTF-8 JSON with paths, line ranges, scores and timings.

Review candidates manually. Even 100% does not prove equivalent behavior.
Example     KodCUDA.exe .\src --engine cuda --verify --json";

        internal static bool Czech = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "cs";
        internal static string Text(string cs, string en) { return Czech ? cs : en; }
        const string Help = @"Kód CUDA 1.1  |  Hledání podobného zdrojového kódu pro Windows x64

KodCUDA.exe <složka nebo soubor> [--against <složka nebo soubor>]
            [--engine auto|cpu|cuda] [--min 60] [--top 12] [--json] [--verify]
            [--no-cache | --cache-dir <složka>] [--cs | --en]

Bez --against hledá nepřekrývající se úseky uvnitř projektu.
S --against porovnává bloky z prvního vstupu jen s druhým vstupem.
--min        Nejnižší podobnost v procentech (30 až 100).
--top        Nejvyšší počet zobrazených dvojic (1 až 100).
--engine     Auto volí RTX pro velké porovnání při napájení ze sítě.
--verify     Vyžádá CUDA a porovná její výsledky s CPU. Může trvat déle.
--no-cache   Vypne čtení i ukládání mezipaměti pro tento běh.
--cache-dir  Zvolí vlastní umístění mezipaměti. Standardně se použije místní složka.
             Ukládají se otisky a bloky. Porovnání se vždy počítá znovu.
--json       Strukturovaný výstup v UTF-8 pro Codex a skripty.

Výsledek je seznam kandidátů k revizi. Ani 100 % nezaručuje stejnou funkci.
Příklad    KodCUDA.exe .\src --engine cuda --verify --json";
        [StructLayout(LayoutKind.Sequential)]
        struct Power {
            public byte ac, flags, percent, saver;
            public uint seconds, full;
        }
        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out Power power);
        static void PrintJson(object data) {
            Console.WriteLine(new JavaScriptSerializer().Serialize(data));
        }
        static int Number(string text, int min, int max, string arg) {
            int value;
            if (!int.TryParse(text, out value) || value < min || value > max)
                throw new ArgumentException(arg + Program.Text(" musí být od ", " must be between ") + min + Program.Text(" do ", " and ") + max + ".");
            return value;
        }
        static int Main(string[] args) {
            Console.OutputEncoding = new UTF8Encoding(false);
            if (args.Contains("--en")) Czech = false;
            if (args.Contains("--cs")) Czech = true;
            args = args.Where(a => a != "--en" && a != "--cs").ToArray();
            bool json = args.Contains("--json");
            try {
                if (args.Length == 0 || args.Contains("--help") || args.Contains("-h")) {
                    Console.WriteLine(Czech ? Help : EnglishHelp); return 0;
                }
                string engine = "auto", first = null, second = null;
                int min = 60, top = 12;
                bool verify = false, useCache = true;
                string cacheDir = null;
                for (int k = 0; k < args.Length; ++k) {
                    string arg = args[k];
                    if (arg == "--json") continue;
                    if (arg == "--verify") { verify = true; continue; }
                    if (arg == "--no-cache") { useCache = false; continue; }
                    if (!arg.StartsWith("--") && first == null) { first = arg; continue; }
                    if (++k >= args.Length) throw new ArgumentException(Program.Text("Chybí hodnota nebo neznámý přepínač ", "Missing value or unknown option ") + arg);
                    switch (arg) {
                        case "--against": second = args[k]; break;
                        case "--cache-dir":
                            cacheDir = args[k];
                            if (String.IsNullOrWhiteSpace(cacheDir) || cacheDir.StartsWith("--"))
                                throw new ArgumentException(Program.Text("Zadej cestu pro --cache-dir.", "Provide a directory after --cache-dir."));
                            break;
                        case "--engine": engine = args[k].ToLowerInvariant(); break;
                        case "--min": min = Number(args[k], 30, 100, arg); break;
                        case "--top": top = Number(args[k], 1, 100, arg); break;
                        default: throw new ArgumentException(Program.Text("Neznámý parametr ", "Unknown argument ") + arg);
                    }
                }
                if (String.IsNullOrWhiteSpace(first)) throw new ArgumentException(Program.Text("Zadej cestu ke zdrojům.", "Provide a source path."));
                if (engine != "auto" && engine != "cuda" && engine != "cpu") throw new ArgumentException(Program.Text("Zvol auto, cpu nebo cuda.", "Select auto, cpu or cuda."));
                if (verify && engine == "cpu") throw new ArgumentException(Program.Text("Pro --verify použij --engine cuda.", "Use --engine cuda with --verify."));
                if (!useCache && cacheDir != null) throw new ArgumentException(Program.Text("Nekombinuj --no-cache a --cache-dir.", "Choose either --no-cache or --cache-dir."));
                return Run(first,second,engine,min,top,verify,json,useCache,cacheDir);
            } catch (Exception e) {
                if (json) PrintJson(new { ok = false, error = e.Message });
                else Console.Error.WriteLine(Program.Text("Chyba. ", "Error. ") + e.Message);
                return 1;
            }
        }
        static int Run(string first, string second, string engine, int min, int top, bool verify,
                       bool json, bool useCache, string cacheDir) {
            var time = Stopwatch.StartNew();
            using (var cache = new SourceCache(useCache,cacheDir)) {
                var input = new Sources(cache);
                string left = input.Read(first,true,second), right = null;
                int split = -1;
                if (second != null) {
                    split = input.blocks.Count;
                    right = input.Read(second,false);
                    if (String.Equals(left.TrimEnd('\\'), right.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                        throw new ArgumentException(Program.Text("Pro porovnání uvnitř jedné složky vynech --against.", "Omit --against to compare within one folder."));
                }
                var scan = new Compare(input.blocks, split, min);
                long prepareMs = time.ElapsedMilliseconds;
                Power power;
                bool known = GetSystemPowerStatus(out power);
                string source = !known || power.ac > 1 ? "unknown" : power.ac == 1 ? "ac" : "battery";
                bool useGpu = engine == "cuda" || verify ||
                    (engine == "auto" && source == "ac" && power.saver == 0 && scan.pairs >= CudaThreshold);
                string device = null, warning = null, actual = "none";
                long? cudaMs = null, cpuMs = null;
                bool? verified = null;
                uint[] results = null;
                var clock = new Stopwatch();
                if (scan.pairs == 0) {
                    if (verify) throw new ArgumentException(Program.Text("Pro ověření jsou potřeba alespoň dva porovnatelné bloky.", "Verification requires at least two comparable blocks."));
                    warning = Program.Text("Žádné porovnatelné dvojice. Zkontroluj rozsah vstupu a podporované přípony.", "No comparable pairs. Check file types and input size.");
                    results = new uint[4 * scan.n];
                }
                if (results == null && useGpu) {
                    clock.Restart();
                    try {
                        results = Cuda.Run(scan.vectors, scan.n, scan.cutoff, out device);
                        cudaMs = clock.ElapsedMilliseconds;
                        actual = "cuda";
                    } catch (Exception e) {
                        if (engine == "cuda" || verify) throw;
                        device = null;
                        warning = Program.Text("CUDA není dostupná, použil se CPU. ", "CUDA unavailable. Using CPU. ") + e.Message;
                    }
                }
                if (results == null || verify) {
                    clock.Restart();
                    var reference = scan.Cpu();
                    cpuMs = clock.ElapsedMilliseconds;
                    if (verify) {
                        if (!results.SequenceEqual(reference)) throw new InvalidOperationException(Program.Text("CUDA a CPU vrátily odlišné výsledky.", "CUDA and CPU returned different results."));
                        verified = true;
                    } else { results = reference; actual = "cpu"; }
                }
                var hits = scan.Rank(results,top);
                long totalMs = time.ElapsedMilliseconds;
                if (json) {
                    PrintJson(new {
                        ok = true, left, right, engine = actual, device, power = source, warning,
                        input.files, input.skipped, input.ignoredDirs, input.oversizedLines,
                        cache = cache.Stats,
                        blocks = scan.n, scan.pairs, minPercent = min, top,
                        timingMs = new { prepare = prepareMs, cuda = cudaMs, cpu = cpuMs, total = totalMs },
                        verified, matches = hits.Select(x => x.AsJson()).ToArray()
                    });
                } else {
                    Console.WriteLine(Program.Text("Kód CUDA   ·   {0}   ·   Soubory {1}   ·   Bloky {2}   ·   Dvojice {3:N0}", "KodCUDA   ·   {0}   ·   Files {1}   ·   Blocks {2}   ·   Pairs {3:N0}"),
                        device ?? (actual == "cpu" ? "CPU" : Program.Text("Bez výpočtu", "No computation")), input.files, scan.n, scan.pairs);
                    if (warning != null) Console.WriteLine(warning);
                    cache.Print();
                    if (input.skipped != 0 || input.ignoredDirs != 0 || input.oversizedLines != 0)
                        Console.WriteLine(Program.Text("Vynechané položky {0}, složky {1}, dlouhé řádky {2}.", "Skipped items {0}, folders {1}, long lines {2}."),input.skipped,input.ignoredDirs,input.oversizedLines);
                    if (right != null) Console.WriteLine("A   {0}\nB   {1}",left,right);
                    foreach (var hit in hits) Console.WriteLine("{0,6:F2} %    {1}:{2}–{3}    ↔    {4}:{5}–{6}",
                        hit.score / 100.0, hit.a.file, hit.a.first, hit.a.last, hit.b.file, hit.b.first, hit.b.last);
                    if (hits.Count == 0 && scan.pairs > 0) Console.WriteLine(Program.Text("Nenalezeny žádné kandidátní dvojice od {0} %.", "No candidates at or above {0}%."), min);
                    Console.WriteLine(Program.Text("Příprava {0} ms{1}{2}   ·   celkem {3} ms", "Preparation {0} ms{1}{2}   ·   total {3} ms"), prepareMs,
                        cudaMs.HasValue ? "   ·   CUDA " + cudaMs + " ms" : "",
                        cpuMs.HasValue ? "   ·   CPU " + cpuMs + " ms" : "", totalMs);
                    if (verify) Console.WriteLine(Program.Text("Ověřeno. Výsledky CUDA a CPU jsou shodné.", "Verified. CUDA and CPU results match."));
                }
                return 0;
            }
        }
    }
}
