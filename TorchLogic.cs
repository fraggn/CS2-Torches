using System;
using System.Collections.Generic;

namespace FraggnAUT.Torches
{
    // Keep the serialized integer values compatible with 1.0.0.
    public enum TorchMode : int { AlwaysOn = 0, AlwaysOff = 1, Automatic = 2 }

    public static class TorchModeRules
    {
        public static bool IsValid(int value) => value >= 0 && value <= 2;
        internal static int Normalize(int value) => IsValid(value) ? value : (int)TorchMode.AlwaysOn;
        internal static bool AcceptClick(int value, int expected, int actual) =>
            expected == actual && IsValid(value);
        public static bool IsLit(int value, bool night) =>
            value != (int)TorchMode.AlwaysOff && (value != (int)TorchMode.Automatic || night);
    }

    internal static class TorchBrightness
    {
        public const int Default = 100;
        public const int Maximum = 200;
        public static bool Valid(int percent) => (uint)percent <= Maximum;
        public static int Normalize(int percent) => Valid(percent) ? percent : Default;
        public static bool AcceptClick(int percent, int expected, int actual) =>
            expected == actual && Valid(percent);

        // Always start with the prefab intensity, never last frame's result.
        // Zero only disables the light. The flame still follows the mode.
        public static float Intensity(float source, int mode, bool night, int percent)
        {
            if (!TorchModeRules.IsLit(mode, night)) return 0f;
            return percent == Default ? source : source * (Normalize(percent) / 100f);
        }
    }

    // 0 follows the material. Positive values store a hue (0..360 degrees)
    // and saturation (0..100 percent), including the hue when white is selected.
    internal static class TorchColors
    {
        internal static bool Valid(int value) => (uint)value <= 361 * 101;
        internal static int Normalize(int value) => Valid(value) ? value : 0;
        internal static bool AcceptClick(int value, int expected, int actual) =>
            expected == actual && Valid(value);

        // Convert the display ramp to the linear RGB used by the game. Run
        // only on edit and load, outside the per-frame lighting job.
        static uint Linear(double value) => (uint)Math.Round(255 * (value <= 0.04045
            ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4)));

        internal static uint Rgb(int value)
        {
            if (value == 0 || !Valid(value)) return FlamePalette.Warm;
            int hue = (value - 1) / 101;
            double saturation = ((value - 1) % 101) / 100.0;
            uint low = Linear(1 - saturation);
            uint mid = Linear(1 - saturation * Math.Abs(hue % 120 - 60) / 60.0);
            switch (hue / 60)
            {
                case 1: return (mid << 16) | 0x00ff00 | low;
                case 2: return (low << 16) | 0x00ff00 | mid;
                case 3: return (low << 16) | (mid << 8) | 0xff;
                case 4: return (mid << 16) | (low << 8) | 0xff;
                case 5: return 0xff0000 | (low << 8) | mid;
                default: return 0xff0000 | (mid << 8) | low;
            }
        }
    }

    [Flags]
    internal enum TorchFields { Color = 1, Brightness = 2, Mode = 4, All = 7 }

    // Only the three existing save components are persisted. A snapshot contains
    // values, never an entity reference or a shared prefab/material.
    internal readonly struct TorchStyle
    {
        public readonly int Color, Brightness, Mode;
        public TorchStyle(int color, int brightness, int mode)
        {
            Color = TorchColors.Normalize(color);
            Brightness = TorchBrightness.Normalize(brightness);
            Mode = TorchModeRules.Normalize(mode);
        }

        public TorchStyle With(TorchStyle source, TorchFields fields)
        {
            if (!Valid(fields)) return this;
            return new TorchStyle(
                (fields & TorchFields.Color) != 0 ? source.Color : Color,
                (fields & TorchFields.Brightness) != 0 ? source.Brightness : Brightness,
                (fields & TorchFields.Mode) != 0 ? source.Mode : Mode);
        }

        public static bool Valid(TorchFields fields) => fields != 0 && (fields & ~TorchFields.All) == 0;
        // A single atomic UI value. -1 denotes no snapshot.
        public int Preview(TorchFields fields) =>
            Color | (Brightness << 16) | (Mode << 24) | ((int)fields << 26);
    }

    // A view-bound selection can address only the immutable list of candidates
    // sent by the simulation. No entity identifiers are accepted from the UI.
    internal static class TorchSelection
    {
        public const int Scale = 9999;
        public static bool Valid(string mask, int count, bool citywide)
        {
            if (count < 1 || mask == null) return false;
            if (citywide) return mask.Length == 0;
            if (mask.Length != count) return false;
            bool any = false;
            foreach (char bit in mask)
            {
                if (bit == '1') any = true;
                else if (bit != '0') return false;
            }
            return any;
        }
    }

    // Only eligible items enter this collection. The common case is a single sort.
    // On overflow, a max-heap keeps the farthest retained item at the root.
    internal sealed class Nearest<T> where T : IComparable<T>
    {
        readonly T[] items;
        public int Count { get; private set; }
        public int Total { get; private set; }
        public T this[int index] => items[index];

        public Nearest(int capacity) => items = new T[capacity];
        public void Clear() => Count = Total = 0;

        public void Add(T value)
        {
            Total++;
            if (Count < items.Length)
            {
                items[Count++] = value;
                return;
            }

            if (Total == Count + 1)
                for (int i = Count / 2 - 1; i >= 0; --i) Sink(i, items[i]);
            if (value.CompareTo(items[0]) < 0) Sink(0, value);
        }

        void Sink(int parent, T value)
        {
            while (2 * parent + 1 < Count)
            {
                int child = 2 * parent + 1;
                if (child + 1 < Count && items[child + 1].CompareTo(items[child]) > 0) child++;
                if (value.CompareTo(items[child]) >= 0) break;
                items[parent] = items[child];
                parent = child;
            }
            items[parent] = value;
        }

        // End the scan before reading. Clear starts a new scan.
        public void Sort() => Array.Sort(items, 0, Count);
    }

    // Keep only successfully requested colors for the current visible set.
    // Missing buffers or temporarily disabled effects are retried at the next scan.
    internal sealed class LightColors<TKey>
    {
        Dictionary<TKey, uint> acknowledged, next;
        public readonly List<KeyValuePair<TKey, uint>> Pending;

        public LightColors(int capacity)
        {
            acknowledged = new Dictionary<TKey, uint>(capacity);
            next = new Dictionary<TKey, uint>(capacity);
            Pending = new List<KeyValuePair<TKey, uint>>(capacity);
        }

        public void BeginScan()
        {
            next.Clear();
            Pending.Clear();
        }

        public void Observe(TKey key, uint color)
        {
            if (acknowledged.TryGetValue(key, out uint old) && old == color)
                next[key] = color;
            else
                Pending.Add(new KeyValuePair<TKey, uint>(key, color));
        }

        public void EndScan()
        {
            var old = acknowledged;
            acknowledged = next;
            next = old;
        }

        public void Forget(TKey key) => acknowledged.Remove(key);

        public void Acknowledge(TKey key, uint color) => acknowledged[key] = color;

        public void Clear()
        {
            BeginScan();
            acknowledged.Clear();
        }
    }
}
