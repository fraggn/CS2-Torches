using System;
using System.Collections.Generic;

namespace FraggnAUT.Torches
{
    internal sealed class FlamePalette
    {
        public const int Side = 4;
        const int Capacity = Side * Side;
        public const uint Warm = 0xff520f;
        readonly uint[] tiles = new uint[Capacity];
        readonly bool[] active = new bool[Capacity];
        readonly List<uint> requested = new List<uint>(Capacity);
        readonly List<uint> missing = new List<uint>(Capacity);
        public readonly List<int> Dirty = new List<int>(Capacity);
        public int Count => requested.Count;
        public uint this[int slot] => tiles[slot];

        public FlamePalette()
        {
            tiles[0] = Warm;
            for (int i = 1; i < Capacity; ++i) tiles[i] = uint.MaxValue;
        }

        public void BeginScan() => requested.Clear();

        static bool NearWarm(uint c) => Math.Abs((int)(c >> 16) - 255) <= 2
            && Math.Abs((int)((c >> 8) & 255) - 82) <= 2 && Math.Abs((int)(c & 255) - 15) <= 2;

        // Preserve the original lowest-15 RGB policy without sorting an unbounded list.
        public void Request(uint color)
        {
            if (NearWarm(color)) return;
            if (requested.Count == Capacity - 1 && color >= requested[Capacity - 2]) return;
            int index = requested.BinarySearch(color);
            if (index >= 0) return;
            if (requested.Count == Capacity - 1) requested.RemoveAt(Capacity - 2);
            requested.Insert(~index, color);
        }

        public void Resolve()
        {
            Dirty.Clear();
            missing.Clear();
            Array.Clear(active, 0, active.Length);
            foreach (uint color in requested)
            {
                int slot = Array.IndexOf(tiles, color, 1);
                if (slot < 0) missing.Add(color);
                else active[slot] = true;
            }

            // Reserve existing matches first. Fill unused slots before evicting cached colors.
            foreach (uint color in missing)
            {
                int slot = Array.IndexOf(tiles, uint.MaxValue, 1);
                if (slot < 0) slot = Array.IndexOf(active, false, 1);
                tiles[slot] = color;
                active[slot] = true;
                Dirty.Add(slot);
            }
        }

        static int Delta(uint a, uint b)
        {
            int r = (int)(a >> 16) - (int)(b >> 16);
            int g = (int)((a >> 8) & 255) - (int)((b >> 8) & 255);
            int bDiff = (int)(a & 255) - (int)(b & 255);
            return r * r + g * g + bDiff * bDiff;
        }

        public int Slot(uint color)
        {
            if (Count == 0 || NearWarm(color)) return 0;
            int best = 0, distance = Delta(color, Warm);
            for (int i = 1; i < Capacity; i++)
            {
                if (!active[i]) continue;
                int d = Delta(color, tiles[i]);
                if (d == 0) return i;
                if (d < distance || (d == distance && best != 0 && tiles[i] < tiles[best]))
                {
                    best = i;
                    distance = d;
                }
            }
            return best;
        }
    }
}
