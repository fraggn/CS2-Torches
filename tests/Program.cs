using System;
using System.Linq;
using FraggnAUT.Torches;

static class Program
{
    static int checks;
    static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception(name);
        checks++;
    }

    static void Modes()
    {
        Check(TorchModeRules.IsLit(0, false) && TorchModeRules.IsLit(0, true), "Legacy default");
        Check(!TorchModeRules.IsLit(1, false) && !TorchModeRules.IsLit(1, true), "Always off");
        Check(!TorchModeRules.IsLit(2, false) && TorchModeRules.IsLit(2, true), "Automatic");
        Check(!TorchModeRules.IsValid(-1) && !TorchModeRules.IsValid(3), "Reject invalid UI values");
        Check(TorchModeRules.Normalize(int.MaxValue) == 0 && TorchModeRules.Normalize(2) == 2,
            "Save normalization");
        Check(TorchModeRules.AcceptClick(2, 11, 11) && !TorchModeRules.AcceptClick(2, 11, 12)
            && !TorchModeRules.AcceptClick(3, 11, 11), "Selection token and bounds");
    }

    static void Brightness()
    {
        float Light(int level, int mode = 0, bool night = false) =>
            TorchBrightness.Intensity(.05f, mode, night, level);
        Check(Light(100) == .05f && Light(0) == 0f && TorchModeRules.IsLit(0, false), "Default and flame only");
        Check(Light(50) == .025f && Light(200) == .1f, "Half and double intensity");
        Check(Light(200, 1, true) == 0f && Light(200, 1) == 0f, "Off wins even at maximum");
        Check(Light(200, 2) == 0f && Light(200, 2, true) == .1f, "Automatic day and night");
        Check(Enumerable.Range(0, 200).All(i => Light(i) < Light(i + 1)), "Continuous intensity range");
        Check(!TorchBrightness.AcceptClick(70, 5, 6) && !TorchBrightness.AcceptClick(-1, 6, 6)
            && !TorchBrightness.AcceptClick(201, 6, 6) && TorchBrightness.AcceptClick(0, 6, 6),
            "Stale and out-of-range events");
        Check(Light(-1) == .05f && Light(int.MaxValue) == .05f, "Invalid stored levels default safely");
    }

    static void ColorSettings()
    {
        int Pack(int h, int s) => 1 + h * 101 + s;
        Check(TorchColors.Rgb(0) == FlamePalette.Warm, "Default flame");
        Check(TorchColors.Normalize(-1) == 0 && TorchColors.Normalize(36462) == 0, "Invalid color in save");
        Check(!TorchColors.AcceptClick(1, 41, 42) && !TorchColors.AcceptClick(int.MaxValue, 42, 42)
            && !TorchColors.AcceptClick(-1, 42, 42), "Stale click or invalid color");
        var rgb = Enumerable.Range(0, 7).Select(i => TorchColors.Rgb(Pack(i * 60, 100))).ToArray();
        Check(rgb.SequenceEqual(new uint[] {0xff0000, 0xffff00, 0x00ff00, 0x00ffff, 0x0000ff, 0xff00ff, 0xff0000}),
            "Hue wheel, including both endpoints");
        Check(TorchColors.Rgb(Pack(147, 0)) == 0xffffff && TorchColors.Rgb(Pack(0, 50)) == 0xff3737,
            "White and partial saturation");
        Check(Enumerable.Range(1, 36461).All(i => TorchColors.Normalize(i) == i
            && TorchColors.Rgb(i) <= 0xffffff && TorchColors.Rgb(i) >= 255), "Valid slider range");
        var palette = new FlamePalette();
        palette.BeginScan();
        foreach (var color in rgb) palette.Request(color);
        palette.Resolve();
        Check(rgb.All(c => palette[palette.Slot(c)] == c), "Wheel colors fit at once");
        var cache = new LightColors<int>(2);
        cache.Acknowledge(11, rgb[0]);
        cache.Acknowledge(12, rgb[0]);
        cache.Forget(11);
        cache.BeginScan();
        cache.Observe(11, rgb[0]);
        cache.Observe(12, rgb[0]);
        cache.EndScan();
        Check(cache.Pending.Count == 1 && cache.Pending[0].Key == 11, "Reset refreshes the selected torch only");
    }

    static void Selection()
    {
        var nearest = new Nearest<int>(1024);
        for (int i = 0; i < 1025; ++i)
            if (TorchModeRules.IsLit(i == 1024 ? 0 : 1, false)) nearest.Add(i);
        nearest.Sort();
        Check(nearest.Count == 1 && nearest[0] == 1024, "1024 dark torches must not hide a lit one");
        foreach (int total in new[] { 0, 1, 255, 256, 1023, 1024, 1025, 12000 })
        {
            var random = new Random(total);
            int[] shuffled = Enumerable.Range(0, total).OrderBy(_ => random.Next()).ToArray();
            foreach (var order in new[] { shuffled, shuffled.Reverse().ToArray(), shuffled.OrderDescending().ToArray() })
            {
                nearest.Clear();
                foreach (int n in order) nearest.Add(n);
                nearest.Sort();
                Check(nearest.Count == Math.Min(total, 1024) && nearest.Total == total, "Capacity and count");
                Check(Enumerable.Range(0, nearest.Count).All(i => nearest[i] == i), "Nearest regardless of order");
            }
        }
        var ties = new Nearest<(float distance, int index)>(2);
        ties.Add((3, 9)); ties.Add((3, 1)); ties.Add((3, 5)); ties.Sort();
        Check(ties[0].index == 1 && ties[1].index == 5, "Ties at cutoff");
    }

    static void Colors()
    {
        var colors = new LightColors<int>(16);
        void Scan(uint color)
        {
            colors.BeginScan();
            colors.Observe(1, color);
            colors.EndScan();
        }
        Scan(0x123456);
        Check(colors.Pending.Count == 1, "First refresh");
        colors.Pending.Clear(); // Effect buffer missing. No acknowledgement.
        Scan(0x123456);
        Check(colors.Pending.Count == 1, "Retry after skipped refresh");
        Scan(0x123457);
        Check(colors.Pending.Single().Value == 0x123457, "Newest color replaces stale retry");
        colors.Acknowledge(1, 0x123457);
        Scan(0x123457);
        Check(colors.Pending.Count == 0, "No repeated requests once queued");
        Scan(0x123456);
        Check(colors.Pending.Count == 1, "Small color changes still matter");
        colors.Acknowledge(1, 0x123456);
        colors.BeginScan(); colors.EndScan();
        Scan(0x123456);
        Check(colors.Pending.Count == 1, "Newly visible torch");
        colors.Acknowledge(1, 0x123456);
        colors.Clear();
        Scan(0x123456);
        Check(colors.Pending.Count == 1, "Clear on city change");
    }

    static void Palette()
    {
        var p = new FlamePalette();
        void Scan(params uint[] colors)
        {
            p.BeginScan();
            foreach (uint c in colors) p.Request(c);
            p.Resolve();
        }
        Scan(0xff520f, 0xfd500d);
        Check(p.Count == 0 && p.Slot(0xfd500d) == 0, "Near-default color");
        Scan(200, 300, 200);
        int a = p.Slot(200), b = p.Slot(300);
        Check(a != b && p.Dirty.Count == 2, "Deduplicate requests");
        Scan(100, 200, 300);
        Check(p.Dirty.Count == 1 && a == p.Slot(200) && b == p.Slot(300), "No slot shifting");
        Scan(300);
        Check(p.Dirty.Count == 0 && p.Slot(300) == b && p.Slot(200) != a, "Exclude inactive slots");
        Scan(200, 300, 100);
        Check(p.Dirty.Count == 0, "Reuse cached tiles");
        Scan(Enumerable.Range(0, 16).Select(i => (uint)i).Reverse().ToArray());
        Check(p.Count == 15 && p.Slot(15) == p.Slot(14), "Overflow chooses nearest active color");
        Check(Enumerable.Range(0,15).All(c => p[p.Slot((uint)c)] == c), "15 exact colors including black");
        Scan(Enumerable.Range(1, 15).Select(i => (uint)i).ToArray());
        Check(p.Dirty.Count == 1, "Full palette replacement updates just one tile");
        Scan();
        Check(p.Slot(1) == 0 && p.Dirty.Count == 0, "Empty palette");
    }

    static void Batch()
    {
        var old = new TorchStyle(101, 42, 2);
        var source = new TorchStyle(22195, 0, 1);
        for (int i = 1; i < 8; ++i)
        {
            var next = old.With(source, (TorchFields)i);
            Check(next.Color == ((i & 1) != 0 ? 22195 : 101), "color mask");
            Check(next.Brightness == ((i & 2) != 0 ? 0 : 42), "brightness mask");
            Check(next.Mode == ((i & 4) != 0 ? 1 : 2), "mode mask");
            int preview = next.Preview((TorchFields)i);
            Check((preview >> 26) == i && (preview & 65535) == next.Color &&
                ((preview >> 16) & 255) == next.Brightness && ((preview >> 24) & 3) == next.Mode, "preview");
        }
        foreach (int i in new [] { -1, 0, 8, 255 })
            Check(old.With(source,(TorchFields)i).Equals(old), "invalid fields");
        Check(TorchSelection.Valid("010",3,false), "select middle candidate");
        Check(TorchSelection.Valid(new string('1',100),100,false), "select 100");
        foreach (var mask in new[] { null, "", "000", "10", "1010", "1a1" })
            Check(!TorchSelection.Valid(mask,3,false), "invalid preview");
        Check(!TorchSelection.Valid("111",3,true) && TorchSelection.Valid("",3,true), "city confirmation");
        Check(!TorchSelection.Valid("",0,true), "empty city");
        Check(old.With(new TorchStyle(0,100,0),TorchFields.All).Equals(new TorchStyle(0,100,0)), "defaults");
    }


    public static void Main()
    {
        Batch(); Modes(); Brightness(); ColorSettings(); Selection(); Colors(); Palette();
        Console.WriteLine($"PASS {checks} checks for batch settings, areas, modes, selection, color retries and palette");
    }
}
