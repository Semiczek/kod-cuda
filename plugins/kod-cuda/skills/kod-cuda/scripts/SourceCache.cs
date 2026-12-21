using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace KodCUDA {
    // One bounded, replaceable snapshot per input root. The key of a record is
    // the digest of the bytes actually parsed, never a name, timestamp or size.
    // Bump Format when tokenization, feature encoding or window rules change.
    internal sealed class SourceCache : IDisposable {
        const int Format = 2, MaxBytes = 64 * 1024 * 1024, MaxSymbols = 500000;
        const int MaxTotal = 256 * 1024 * 1024;
        readonly SHA256 sha;
        readonly string directory;
        string target, warning;
        int hits, misses, writes, storedBytes;
        bool writable, primary, reindexed;
        readonly Dictionary<string, ArraySegment<byte>> previous = new Dictionary<string, ArraySegment<byte>>();
        readonly Dictionary<string, ArraySegment<byte>> next = new Dictionary<string, ArraySegment<byte>>();

        // IDs belong to the current scan, including the second input of --against.
        // Only fingerprints and IDs go to disk. Record the first use of every
        // symbol in each file, even for lines which yield no comparison window.
        readonly Dictionary<string, int> symbolIds = new Dictionary<string, int>();
        readonly List<string> fingerprints = new List<string> { null };
        readonly HashSet<int> seen = new HashSet<int>();
        readonly List<int> order = new List<int>();
        int[] remap = new int[256];
        public bool Enabled { get { return sha != null; } }
        public object Stats {
            get { return new { enabled = Enabled, hits, misses, writes, directory, warning }; }
        }
        public void Print() {
            if (Enabled) Console.WriteLine(Program.Text("Mezipaměť   ·   načteno {0}   ·   nově zpracováno {1}", "Cache   ·   reused {0}   ·   processed {1}"),hits,misses);
            if (warning != null) Console.WriteLine(warning);
        }
        public SourceCache(bool enabled, string location) {
            if (!enabled) return;
            try {
                if (location == null) {
                    var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                    // Codex can give each command a new local-app-data directory.
                    // Use the stable Codex workspace, never the source tree or OneDrive.
                    var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                    var workspace = Path.Combine(home, "Documents", "Codex");
                    if (local.IndexOf(@"#!sandbox.",StringComparison.OrdinalIgnoreCase) >= 0 &&
                        home.Length != 0 && Directory.Exists(workspace)) {
                        location = Path.Combine(workspace, ".kodcuda-cache");
                    } else {
                        if (local.Length == 0) throw new IOException(Program.Text("Chybí místní složka aplikací.", "Local app data directory unavailable."));
                        location = Path.Combine(local, "KodCUDA", "Cache");
                    }
                }
                directory = Path.Combine(Path.GetFullPath(location), "v" + Format);
                Directory.CreateDirectory(directory);
                if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException(Program.Text("Složka je odkaz.", "Directory is a reparse point."));
                sha = new SHA256CryptoServiceProvider();
            } catch (Exception e) {
                if (!CacheError(e)) throw;
                warning = Program.Text("Mezipaměť je nedostupná, pokračuji bez ní. ", "Cache unavailable. Continuing without it. ") + e.Message;
            }
        }
        static bool CacheError(Exception e) {
            return e is IOException || e is UnauthorizedAccessException || e is InvalidDataException ||
                e is ArgumentException || e is NotSupportedException || e is CryptographicException ||
                e is System.Security.SecurityException;
        }
        public void Dispose() { if (sha != null) sha.Dispose(); }
        public string Key(byte[] bytes) { return Convert.ToBase64String(sha.ComputeHash(bytes)); }
        int Intern(string key) {
            int id;
            if (!symbolIds.TryGetValue(key,out id)) {
                id = fingerprints.Count;
                if (id > MaxSymbols) throw new InvalidOperationException(Program.Text("Příliš mnoho různých tokenů. Vyber menší složku.", "Too many distinct tokens. Select a smaller folder."));
                symbolIds.Add(key,id);
                fingerprints.Add(key);
            }
            return id;
        }
        public int Token(string value) {
            // Regex can return an isolated UTF-16 surrogate. Encode its raw code
            // units so two different symbols never collapse to a replacement char.
            byte[] binary = new byte[value.Length*2];
            Buffer.BlockCopy(value.ToCharArray(),0,binary,0,binary.Length);
            return Intern(Key(binary));
        }
        public void Note(int id) { if (writable && seen.Add(id)) order.Add(id); }
        static void Require(bool ok) {
            if (!ok) throw new InvalidDataException(Program.Text("Neplatný obsah mezipaměti.", "Invalid cache contents."));
        }
        static string ReadKey(BinaryReader r) {
            byte[] data = r.ReadBytes(32);
            Require(data.Length == 32);
            return Convert.ToBase64String(data);
        }
        public void Begin(string root, bool firstInput) {
            if (!Enabled) return;
            previous.Clear();
            next.Clear();
            storedBytes = 36;
            writable = true;
            primary = firstInput;
            reindexed = false;
            var identity = root.TrimEnd('\\','/').ToUpperInvariant() + "\0" + CultureInfo.CurrentCulture.Name;
            string file = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(identity))).Replace("-","");
            target = Path.Combine(directory,file + ".kdc");
            try {
                if (!File.Exists(target)) return;
                byte[] data;
                using (var stream = new FileStream(target,FileMode.Open,FileAccess.Read,FileShare.Read | FileShare.Delete)) {
                    Require(stream.Length >= 36 && stream.Length <= MaxBytes);
                    data = new BinaryReader(stream).ReadBytes((int)stream.Length);
                    Require(data.Length == stream.Length);
                }
                int end = data.Length - 32;
                var digest = sha.ComputeHash(data,0,end);
                for (int i=0; i<32; ++i) Require(digest[i] == data[end+i]);
                using (var input = new MemoryStream(data,0,end,false))
                using (var reader = new BinaryReader(input)) {
                    Require(reader.ReadInt32() == Format);
                    while (input.Position < end) {
                        string key = ReadKey(reader);
                        int size = reader.ReadInt32();
                        Require(size >= 12 && size <= end-input.Position && previous.Count < 200000);
                        previous.Add(key,new ArraySegment<byte>(data,(int)input.Position,size));
                        input.Position += size;
                    }
                }
            } catch (Exception e) {
                if (!CacheError(e)) throw;
                previous.Clear();
                warning = Program.Text("Mezipaměť nešla načíst, vytvářím ji znovu. ", "Cannot read cache. Rebuilding. ") + e.Message;
            }
        }
        void Keep(string key, ArraySegment<byte> record) {
            if (!writable || next.ContainsKey(key)) return;
            if (record.Count > MaxBytes-storedBytes-36) {
                writable = false;
                next.Clear();
                warning = Program.Text("Mezipaměť pro tento vstup přesáhla 64 MiB. Výsledek se spočítal bez uložení.", "Cache exceeded 64 MiB for this root. Skipped cache write.");
                return;
            }
            next.Add(key,record);
            storedBytes += 36 + record.Count;
        }
        public bool Restore(string key, string name, List<Block> blocks, int limit, out int large) {
            large = 0;
            ArraySegment<byte> record;
            if (previous.TryGetValue(key,out record)) {
                try {
                    Decode(key,record,name,blocks,limit,out large);
                    Keep(key,record);
                    hits++;
                    return true;
                } catch (Exception e) {
                    if (!CacheError(e)) throw;
                    Array.Clear(remap,0,remap.Length);
                    previous.Remove(key);
                    warning = Program.Text("Poškozený záznam mezipaměti byl vynechán. ", "Skipped a damaged cache record. ") + e.Message;
                }
            }
            seen.Clear();
            order.Clear();
            return false;
        }
        void Decode(string key, ArraySegment<byte> record, string name, List<Block> blocks, int limit, out int large) {
            // Validate the record before touching global state. No object deserialization.
            using (var input = new MemoryStream(record.Array,record.Offset,record.Count,false))
            using (var r = new BinaryReader(input)) {
                large = r.ReadInt32();
                int n = r.ReadInt32();
                Require(large >= 0 && large <= 1024 && n >= 0 && n <= MaxSymbols && n <= (input.Length-input.Position)/36);
                int[] ids = new int[n];
                string[] keys = new string[n];
                int maxId = 0;
                for (int i=0; i<n; ++i) {
                    int old = ids[i] = r.ReadInt32();
                    Require(old >= 1 && old <= MaxSymbols);
                    maxId = Math.Max(maxId,old);
                    keys[i] = ReadKey(r);
                }
                int count = r.ReadInt32();
                Require(count >= 0 && count <= limit && count <= (input.Length-input.Position)/108);
                var decoded = new Block[count];
                for (int j=0; j<count; ++j) {
                    int first = r.ReadInt32(), last = r.ReadInt32(), length = r.ReadInt32();
                    Require(first > 0 && last >= first && last <= 1048576 && length >= 12 && length <= 8192 &&
                        length <= (input.Length-input.Position)/8);
                    var grams = new ulong[length];
                    Buffer.BlockCopy(record.Array,record.Offset+(int)input.Position,grams,0,length*8);
                    input.Position += length*8;
                    decoded[j] = new Block { file=name,first=first,last=last,grams=grams };
                }
                Require(input.Position == input.Length);
                if (remap.Length <= maxId) Array.Resize(ref remap,Math.Max(remap.Length*2,maxId+1));
                for (int i=0; i<n; ++i) {
                    Require(remap[ids[i]] != -1);
                    remap[ids[i]] = -1;
                }
                foreach (var b in decoded) {
                    ulong prev = 0;
                    foreach (ulong g in b.grams) {
                        int a=(int)(g>>42), d=(int)((g>>21)&0x1fffff), c=(int)(g&0x1fffff);
                        Require(g > prev && a <= maxId && d <= maxId && c > 0 && c <= maxId &&
                            (a==0 || remap[a]==-1) && (d==0 || remap[d]==-1) && remap[c]==-1);
                        prev=g;
                    }
                }
                if (count > limit-blocks.Count) throw new InvalidOperationException(Program.Text("Přes 48 000 bloků. Vyber menší část projektu.", "More than 48,000 blocks. Select a smaller input."));
                bool changed = false;
                for (int i=0; i<n; ++i) {
                    int id = remap[ids[i]] = Intern(keys[i]);
                    changed |= id != ids[i];
                }
                if (changed) {
                    // An edit, file order or a different --against input may shift IDs.
                    // Re-map the cached triples without rereading tokens or changing rank.
                    foreach (var b in decoded) {
                        for (int k=0; k<b.grams.Length; ++k) {
                            ulong g = b.grams[k];
                            b.grams[k] = ((ulong)remap[g>>42]<<42) | ((ulong)remap[(g>>21)&0x1fffff]<<21) |
                                (uint)remap[g&0x1fffff];
                        }
                        Array.Sort(b.grams);
                    }
                }
                blocks.AddRange(decoded);
                if (changed && primary && writable && !next.ContainsKey(key)) {
                    // Settle on the new numbering once after an edit or rename.
                    // A secondary input can have a different prefix on each scan.
                    for (int i=0; i<n; ++i) ids[i]=remap[ids[i]];
                    Pack(key,blocks,blocks.Count-count,large,ids);
                    reindexed = true;
                }
            }
        }
        public void Remember(string key, List<Block> blocks, int start, int large) {
            misses++;
            if (!writable || next.ContainsKey(key)) return;
            Pack(key,blocks,start,large,order);
        }
        void Pack(string key, List<Block> blocks, int start, int large, IList<int> tokens) {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms)) {
                w.Write(large);
                w.Write(tokens.Count);
                foreach (int id in tokens) {
                    w.Write(id);
                    w.Write(Convert.FromBase64String(fingerprints[id]));
                }
                w.Write(blocks.Count-start);
                byte[] data = new byte[0];
                for (int i=start; i<blocks.Count; ++i) {
                    var b = blocks[i];
                    w.Write(b.first); w.Write(b.last); w.Write(b.grams.Length);
                    int bytes = b.grams.Length*8;
                    if (data.Length < bytes) data = new byte[bytes];
                    Buffer.BlockCopy(b.grams,0,data,0,bytes);
                    w.Write(data,0,bytes);
                }
                Keep(key,new ArraySegment<byte>(ms.ToArray()));
            }
        }
        public void Finish() {
            if (!Enabled || !writable || (!reindexed && previous.Count == next.Count && next.Keys.All(previous.ContainsKey))) return;
            // Keep the atomic replacement on the same volume without extending
            // the already long SHA-256 file name beyond the Framework path limit.
            string temp = Path.Combine(directory,Guid.NewGuid().ToString("N") + ".tmp");
            try {
                using (var ms = new MemoryStream(storedBytes))
                using (var w = new BinaryWriter(ms)) {
                    w.Write(Format);
                    foreach (var pair in next) {
                        w.Write(Convert.FromBase64String(pair.Key));
                        var a = pair.Value;
                        w.Write(a.Count);
                        w.Write(a.Array,a.Offset,a.Count);
                    }
                    w.Write(sha.ComputeHash(ms.GetBuffer(),0,(int)ms.Length));
                    using (var file = new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                        ms.WriteTo(file);
                }
                if (File.Exists(target)) File.Replace(temp,target,null);
                else File.Move(temp,target);
                writes++;
                Trim();
            } catch (Exception e) {
                if (!CacheError(e)) throw;
                warning = Program.Text("Mezipaměť nelze uložit nebo zmenšit. ", "Failed to write or prune the cache. ") + e.Message;
            } finally {
                try { if (File.Exists(temp)) File.Delete(temp); }
                catch (IOException) {} catch (UnauthorizedAccessException) {}
            }
        }
        void Trim() {
            // Only our versioned cache files, never subfolders or project files.
            long total = storedBytes;
            foreach (var entry in new DirectoryInfo(directory).EnumerateFiles("*.kdc").OrderByDescending(f=>f.LastWriteTimeUtc)) {
                if (entry.FullName.Equals(target,StringComparison.OrdinalIgnoreCase) ||
                    entry.Name.Length != 68 || !entry.Name.Take(64).All(Uri.IsHexDigit) ||
                    (entry.Attributes & FileAttributes.ReparsePoint)!=0) continue;
                if (entry.Length > MaxTotal-total) entry.Delete();
                else total += entry.Length;
            }
        }
    }
}
