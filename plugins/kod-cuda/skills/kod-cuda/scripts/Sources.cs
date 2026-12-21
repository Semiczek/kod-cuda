using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace KodCUDA {
    internal sealed class Block {
        public string file;
        public int first, last;
        public ulong[] grams;
        public object Location() { return new { file, first, last }; }
        public bool Overlaps(Block other) {
            return file == other.file && first <= other.last && other.first <= last;
        }
    }

    internal sealed class Sources {
        const int Height = 8, Stride = 3;
        const int MaxWindows = 48000, MaxBytes = 64 * 1024 * 1024;
        static readonly HashSet<string> Extensions = Set(
            ".cs .js .jsx .ts .tsx .mjs .cjs .py .pyw .java .kt .kts .swift .go .rb .rs .php " +
            ".c .cc .h .cpp .hpp .cxx .m .mm .cu .cuh .gd .dart .scala .lua .sql .ps1 .psm1 " +
            ".css .scss .vue .svelte .astro .html .xaml .razor .cshtml .sh .vb .fs .r .jl .ex .exs");
        static readonly HashSet<string> Ignore = Set(
            "node_modules vendor packages bin obj dist build target venv __pycache__ coverage " +
            "out outputs generated androidTestResults intermediates tmp logs bower_components");
        static HashSet<string> Set(string words) {
            return new HashSet<string>(words.Split(' '), StringComparer.OrdinalIgnoreCase);
        }
        static readonly Regex Token = new Regex(
            @"[\p{L}_$][\p{L}\p{N}_$]*|[0-9]+(?:\.[0-9]+)?|=>|->|==|!=|<=|>=|&&|\|\||\?\?|[^\s]",
            RegexOptions.CultureInvariant);
        readonly Dictionary<string, int> symbols = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly SourceCache cache;
        public Sources(SourceCache cache) { this.cache = cache; }
        public readonly List<Block> blocks = new List<Block>();
        public int files, skipped, ignoredDirs, oversizedLines;
        long bytes;
        int entries;
        public string Read(string path, bool firstInput, string otherRoot = null) {
            string root = Path.GetFullPath(path);
            if (!File.Exists(root) && !Directory.Exists(root)) throw new ArgumentException(Program.Text("Cesta neexistuje. ", "Path not found. ") + root);
            cache.Begin(root,firstInput);
            if (File.Exists(root)) {
                if (!Allowed(new FileInfo(root))) throw new ArgumentException(Program.Text("Nepodporovaný vstup. Zadej zdrojový soubor do 1 MiB.", "Unsupported input. Use a source file up to 1 MiB."));
                Parse(root, Path.GetFileName(root));
            } else {
                string prefix = root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                // Reserve a nested second input for its own side of --against.
                // Otherwise the first traversal consumes every path in it.
                string exclude = otherRoot == null ? null : Path.GetFullPath(otherRoot).TrimEnd('\\');
                Walk(new DirectoryInfo(root), prefix, 0, exclude);
            }
            cache.Finish();
            return root;
        }
        static bool Allowed(FileInfo f) {
            if ((f.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.Offline)) != 0 ||
                f.Name.StartsWith(".") || !Extensions.Contains(f.Extension) || f.Length > 1024 * 1024) return false;
            string name = f.Name.ToLowerInvariant();
            return !name.EndsWith(".min.js") && !name.EndsWith(".min.css") &&
                !name.EndsWith(".g.cs") && !name.EndsWith(".designer.cs") && !name.EndsWith(".d.ts");
        }
        void Walk(DirectoryInfo dir, string prefix, int depth, string exclude) {
            if (depth > 48 || (dir.Attributes & FileAttributes.ReparsePoint) != 0) { ignoredDirs++; return; }
            FileSystemInfo[] list;
            try { list = dir.GetFileSystemInfos(); }
            catch (Exception e) {
                if (depth == 0 || !(e is IOException || e is UnauthorizedAccessException)) throw;
                skipped++; return;
            }
            entries += list.Length;
            if (entries > 200000) throw new InvalidOperationException(Program.Text("Příliš mnoho položek. Vyber menší část projektu.", "Too many entries. Select a smaller folder."));
            foreach (var item in list.OrderBy(x => x.Name, StringComparer.Ordinal)) {
                try {
                    if (String.Equals(item.FullName, exclude, StringComparison.OrdinalIgnoreCase)) { skipped++; continue; }
                    var child = item as DirectoryInfo;
                    if (child != null) {
                        if (child.Name.StartsWith(".") || Ignore.Contains(child.Name) ||
                            (child.Attributes & (FileAttributes.Hidden | FileAttributes.ReparsePoint)) != 0) {
                            ignoredDirs++; continue;
                        }
                        Walk(child, prefix, depth + 1, exclude);
                    } else if (Extensions.Contains(item.Extension)) {
                        if (Allowed((FileInfo)item)) Parse(item.FullName, item.FullName.Substring(prefix.Length).Replace('\\','/'));
                        else skipped++;
                    }
                } catch (Exception e) {
                    if (!(e is IOException || e is UnauthorizedAccessException || e is DecoderFallbackException)) throw;
                    skipped++;
                }
            }
        }
        int Symbol(string text) {
            int id;
            if (!symbols.TryGetValue(text, out id)) {
                id = cache.Enabled ? cache.Token(text) : symbols.Count + 1;
                if (id > 500000) throw new InvalidOperationException(Program.Text("Příliš mnoho různých tokenů. Vyber menší složku.", "Too many distinct tokens. Select a smaller folder."));
                symbols.Add(text, id);
            }
            if (cache.Enabled) cache.Note(id);
            return id;
        }
        // Each token ID fits into 21 bits. The triplet is stored losslessly for the final score.
        ulong[] Line(string text) {
            var values = new List<ulong>();
            ulong previous = 0;
            foreach (Match m in Token.Matches(text)) {
                previous = ((previous & 0x3ffffffffffUL) << 21) | (uint)Symbol(m.Value);
                values.Add(previous);
            }
            return values.ToArray();
        }
        void Parse(string path, string name) {
            // A single file may also be part of the folder passed to --against.
            if (!seen.Add(Path.GetFullPath(path))) { skipped++; return; }
            byte[] raw = File.ReadAllBytes(path);
            if (raw.Length > 1024*1024) { skipped++; return; }
            bytes += raw.Length;
            if (bytes > MaxBytes) throw new InvalidOperationException(Program.Text("Vstup je větší než 64 MiB. Vyber menší složku.", "Input exceeds 64 MiB. Select a smaller folder."));
            string key = null;
            if (cache.Enabled) {
                key = cache.Key(raw);
                int large;
                if (cache.Restore(key,name,blocks,MaxWindows,out large)) {
                    oversizedLines += large;
                    files++;
                    return;
                }
            }
            string data;
            using (var stream = new MemoryStream(raw,false))
            using (var reader = new StreamReader(stream,new UTF8Encoding(false,true),true))
                data = reader.ReadToEnd();
            if (data.IndexOf('\0') >= 0) { skipped++; return; }
            int before = blocks.Count, priorLarge = oversizedLines;
            ParseText(data,name);
            if (cache.Enabled) cache.Remember(key,blocks,before,oversizedLines-priorLarge);
        }
        void ParseText(string data, string name) {
            var lines = new List<ulong[]>();
            var positions = new List<int>();
            using (var input = new StringReader(data)) {
                int row = 0;
                for (string line; (line = input.ReadLine()) != null;) {
                    row++;
                    string s = line.Trim();
                    if (s.Length > 1024) { oversizedLines++; continue; }
                    if (s.Length == 0 || s.StartsWith("//") || s.StartsWith("#") || s.StartsWith("/*") ||
                        s.StartsWith("-- ") || s.StartsWith("* ") || !s.Any(char.IsLetterOrDigit)) continue;
                    // Repeated import lists tend to dominate otherwise unrelated files.
                    if ((s.StartsWith("using ") && s.EndsWith(";") && !s.Contains("(") && !s.Contains("=")) ||
                        s.StartsWith("import ") || (s.StartsWith("from ") && s.Contains(" import "))) continue;
                    lines.Add(Line(s)); positions.Add(row);
                }
            }
            files++;
            if (lines.Count < 6) return;
            int width = Math.Min(Height, lines.Count);
            var grams = new HashSet<ulong>();
            for (int start = 0;; start = Math.Min(start + Stride, lines.Count - width)) {
                grams.Clear();
                for (int k = start; k < start + width; k++) grams.UnionWith(lines[k]);
                if (grams.Count >= 12) {
                    if (blocks.Count >= MaxWindows) throw new InvalidOperationException(Program.Text("Přes 48 000 bloků. Vyber menší část projektu.", "More than 48,000 blocks. Select a smaller input."));
                    var features = grams.ToArray();
                    Array.Sort(features);
                    blocks.Add(new Block { file = name, first = positions[start], last = positions[start + width - 1], grams = features });
                }
                if (start + width == lines.Count) break;
            }
        }
    }
}
