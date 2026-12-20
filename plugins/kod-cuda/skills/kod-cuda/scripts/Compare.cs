using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace KodCUDA {
    internal sealed class Hit {
        public Block a, b;
        public int score;
        public object AsJson() {
            return new { similarityPercent = score / 100.0, left = a.Location(), right = b.Location() };
        }
    }

    internal sealed class Compare {
        readonly List<Block> blocks;
        readonly bool cross;
        public readonly int n;
        public readonly uint[] vectors;
        public readonly uint cutoff;
        public long pairs;
        readonly int minimum;

        public Compare(List<Block> input, int split, int percent) {
            blocks = input;
            n = input.Count;
            cross = split >= 0;
            minimum = percent * 100;
            cutoff = (uint)Math.Max(1, minimum - 1500);
            vectors = new uint[34 * n];
            for (int i = 0; i < n; ++i) {
                int j = i + 1;
                if (cross) j = i < split ? split : n;
                else while (j < n && blocks[i].Overlaps(blocks[j])) j++;
                pairs += n - j;
                vectors[i] = (uint)j;
                foreach (ulong feature in blocks[i].grams) {
                    // Fold the triplet into a 1024-bit presence vector for a fast initial ranking.
                    uint bit = (uint)(unchecked(feature * 11400714819323198485UL) >> 54);
                    vectors[(2 + (int)(bit >> 5)) * n + i] |= 1u << (int)(bit & 31);
                }
                for (int word = 2; word < 34; ++word) vectors[n+i] += PopCount(vectors[word*n+i]);
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static uint PopCount(uint x) {
            x -= (x >> 1) & 0x55555555;
            x = ((x >> 2) & 0x33333333) + (x & 0x33333333);
            return unchecked((((x + (x >> 4)) & 0x0f0f0f0f) * 0x01010101u) >> 24);
        }

        public uint[] Cpu() {
            var output = new uint[n * 4];
            // Process adjacent words together on the CPU. The GPU uses transposed vectors.
            var rows = new uint[n * 32];
            for (int i = 0; i < n; ++i)
                for (int w = 0; w < 32; ++w) rows[i*32+w] = vectors[(w+2)*n+i];
            var options = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 2) };
            Parallel.For(0, n, options, i => {
                for (int j = (int)vectors[i]; j < n; ++j) {
                    uint common = 0;
                    for (int w = 0; w < 32; ++w) common += PopCount(rows[i*32+w] & rows[j*32+w]);
                    uint score = common * 20000 / (vectors[n+i] + vectors[n+j]);
                    if (score < cutoff) continue;
                    int slot = i*4 + (j & 3);
                    uint packed = (score << 16) | (65535u - (uint)j);
                    if (packed > output[slot]) output[slot] = packed;
                }
            });
            return output;
        }

        static int Confirm(ulong[] x, ulong[] y) {
            int i = 0, j = 0, common = 0;
            while (i < x.Length && j < y.Length) {
                if (x[i] < y[j]) i++;
                else if (x[i] > y[j]) j++;
                else { common++; i++; j++; }
            }
            return 20000 * common / (x.Length + y.Length);
        }
        public List<Hit> Rank(uint[] winners, int top) {
            var hits = new List<Hit>();
            for (int slot = 0; slot < winners.Length; slot++) {
                if (winners[slot] == 0) continue;
                int i = slot / 4, j = 65535 - (int)(winners[slot] & 65535);
                if (j < vectors[i] || j >= n) throw new InvalidOperationException(Program.Text("Neplatná dvojice bloků.", "Invalid block pair."));
                int score = Confirm(blocks[i].grams, blocks[j].grams);
                if (score >= minimum) hits.Add(new Hit { a = blocks[i], b = blocks[j], score = score });
            }
            var selected = new List<Hit>();
            foreach (var h in hits.OrderByDescending(x => x.score)) {
                if (selected.Any(x =>
                    (x.a.Overlaps(h.a) && x.b.Overlaps(h.b)) ||
                    (!cross && x.b.Overlaps(h.a) && x.a.Overlaps(h.b)))) continue;
                selected.Add(h);
                if (selected.Count == top) break;
            }
            return selected;
        }
    }
}
