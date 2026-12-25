using System;
using System.Drawing.Imaging;
using System.IO;

namespace GpuProfileSwitch
{
    // The pictures for the README, drawn by the real code with made-up profiles and readings: tests.exe --pictures <folder> [de]
    static class Pictures
    {
        static readonly double[] Clock = { 0, 2100, 1950, 1800, 1500 }, Volt = { 0, 1, .925, .85, .75 };

        public static int Make(string dir, bool de)
        {
            Directory.CreateDirectory(dir);
            Func<int, bool, Values> saved = (slot, large) => Text(Clock[slot], Volt[slot], de, large);
            var states = new[]
            {
                new TileData { Pick = 3, Active = 3, V = Text(1785, .844, de, false) },
                new TileData { Arrow = -1, Pick = 4, Active = 3, RestAlpha = 0, Progress = .6, V = saved(4, true) },
                new TileData { Arrow = 1, Pick = 1, Active = 3, Boost = true, RestAlpha = 0, Progress = .6, V = saved(1, true) },
                new TileData { Pick = 1, Active = 1, Boost = true, RingBoost = true, V = Text(2085, .994, de, false) },
            };
            for (int i = 0; i < states.Length; i++) Save(states[i], Path.Combine(dir, "state-" + (i + 1) + ".png"));

            // One round, ten pictures per second: P3 → P4 → P1 (boost), then P2 → P3. Every profile has a name.
            var s = new Selection(); var v = new ValueView(); var m = new MarkView(); int arrow = 0; var c = new CardState { Active = 3, Used = 15 }; int next = 0; double due = 0;
            var press = new[] { 12, 20, 100, 108 }; var name = new IntroView(); var names = new[] { "", "Boost", "Games", "Standard", de ? "Leise" : "Quiet" }; int applied = 0; bool named = false;
            for (int f = 0; f < 188; f++)
            {
                double t = 100 + f * .1;
                if (due > 0 && t >= due) { c.Active = next; due = 0; }
                int go = s.Step(t, c, ""); if (go != 0) { next = go; due = t + .3; }
                if (Array.IndexOf(press, f) >= 0) { int before = s.Pick != 0 ? s.Pick : c.Active; s.Press(t, c); arrow = s.Pick == 0 ? 0 : Clock[s.Pick] > Clock[before] ? 1 : -1; }
                int slot = s.Pick != 0 ? s.Pick : c.Active; double wave = Math.Sin(f / 7 * 2.1) * .008;
                if (s.Applied != applied) { applied = s.Applied; name.Start(t, names[slot], v.Shown(t), true); }
                if (s.Preview) name.Cancel();
                v.Set(t, s.Preview ? saved(slot, true) : Text(Math.Round(Clock[slot] * (.985 + wave) / 15) * 15, Volt[slot] * (.99 + wave / 2), de, false), s.Preview, named); named = name.Active(t);
                m.Set(t, s.Pick != 0 ? arrow : 0, slot, slot == 1, false);
                Save(new TileData { Arrow = m.Arrow, OldArrow = m.OldArrow, OldBoost = m.OldBoost, Direction = m.Direction, Slide = m.Slide(t), Pick = slot, Active = c.Active, Boost = slot == 1, RingBoost = c.Active == 1, Progress = s.Ring(t), LoadAlpha = s.LoadAlpha(t), RestAlpha = s.RestAlpha(t), V = name.Shown(t, v.Shown(t)), Old = name.Before(t, v.Shown(t)), Flip = name.Flip(t), From = v.From(t), To = v.To(t), RollClock = v.Clock(t), RollVolt = v.Volt(t) },
                     Path.Combine(dir, "film-" + f.ToString("000") + ".png"));
            }
            return 0;
        }

        static Values Text(double mhz, double volt, bool de, bool large) { var c = new CardState { MHz = mhz, Volt = volt }; return new Values { Clock = c.MHzText, Unit = "MHz", Volt = c.VoltText(de), Large = large }; }
        static void Save(TileData d, string file) { using (var b = Tile.Draw(d)) b.Save(file, ImageFormat.Png); }
    }
}
