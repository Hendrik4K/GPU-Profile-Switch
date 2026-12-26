using System;
using System.Collections.Generic;
using System.Linq;

namespace GpuProfileSwitch
{
    // Made-up time and made-up cards: nothing here touches Afterburner.
    static class Tests
    {
        static int bad, all;
        static void Is(bool ok, string what) { all++; if (!ok) bad++; Console.WriteLine((ok ? "  [ok]   " : "  [FAIL] ") + what); }

        // A key with a clock: every step is one frame of 0.1 s.
        sealed class Run
        {
            public Selection S = new Selection { Flow = -100 }; public CardState C = new CardState { Active = 3, Used = 15 };
            public double T = 100, Jump, Delay = .5; double last = -1; public List<int> Sent = new List<int>(); public bool Card = true;
            double due = -1; int next;
            public double F { get { return S.Ring(T); } }
            public bool AtRest { get { return S.Pick == 0 && S.RestAlpha(T) == 1 && S.LoadAlpha(T) == 0 && !S.Moving(T); } }
            public void Press() { double f = F, a = S.RestAlpha(T); S.Press(T, C); Jump = Math.Max(Jump, Math.Max(Math.Abs(F - f), Math.Abs(S.RestAlpha(T) - a))); }
            public void Go(double sec)
            {
                for (int i = (int)Math.Round(sec * 10); i > 0; i--)
                {
                    T += .1;
                    if (due > 0 && T >= due) { C.Active = next; due = -1; }
                    int p = S.Step(T, C, "bad");
                    if (p != 0) { Sent.Add(p); if (Card) { next = p; due = T + Delay; } }
                    if (S.Pick != 0 || !S.Moving(T)) last = S.Ring(T) >= 1 || S.Ring(T) == 0 ? -1 : last; if (S.LoadAlpha(T) == 0) last = -1; /* not visible any more */ if (last >= 0) Jump = Math.Max(Jump, Math.Abs(S.Ring(T) - last)); last = S.Ring(T);
                }
            }
            public string Sends { get { return string.Join(",", Sent); } }
        }

        // The movement of the ring, looked at every 5 ms: place and speed must not jump, also not at a press. Back at the active profile it stands still at once.
        sealed class Fine
        {
            public Selection S = new Selection(); public CardState C = new CardState { Active = 3, Used = 31 }; public double T = 100, Last, PlaceJump, SpeedJump, PressJump, Low = 9, High = -9, SentAt; public int Sends;
            public double X { get { return S.Ring(T); } } public double V { get { return S.RingSpeed(T); } }
            public Fine(double sec, double flow) { S.FillSec = sec; S.Flow = flow; }
            public void Press() { double x = X, v = V; S.Press(T, C); PressJump = Math.Max(PressJump, Math.Max(Math.Abs(X - x), S.Pick == 0 ? Math.Abs(V) : Math.Abs(V - v))); Last = T; }
            public void Go(double sec)
            {
                for (int i = (int)Math.Round(sec / .005); i > 0; i--)
                {
                    double x = X, v = V; bool on = S.Pick != 0 && Sends == 0; T += .005;
                    if (S.Step(T, C, "") != 0) { Sends++; SentAt = T - Last; }
                    if (Sends > 0) continue;
                    double y = X; if (S.Pick == 0 && y == 0) continue;
                    if (on || S.Preview) { PlaceJump = Math.Max(PlaceJump, Math.Abs(y - x)); SpeedJump = Math.Max(SpeedJump, Math.Abs(V - v)); }
                    Low = Math.Min(Low, y); High = Math.Max(High, y);
                }
            }
        }

        static void Moves()
        {
            Console.WriteLine("Movement of the ring");
            string broke = ""; for (double e = -12; e <= 0; e += .02) foreach (double q in new[] { Math.Pow(10, e), 1 - Math.Pow(10, e) }) try { using (Tile.Draw(new TileData { Pick = 4, Active = 3, Arrow = -1, RestAlpha = 0, Progress = q })) { } } catch (Exception) { broke += q + " "; }
            Is(broke == "", "every filling can be drawn, from a trace to almost full" + broke);
            Func<double, double, double, bool> about = (a, b, e) => Math.Abs(a - b) <= e;
            var f = new Fine(4, -75); f.Press(); var v = new List<double>(); for (int i = 0; i < 39; i++) { f.Go(.1); v.Add(f.V); }
            bool up = true; for (int i = 1; i < v.Count; i++) up &= v[i] >= v[i - 1] - 1e-9; f.Go(.09); double x1 = f.X; f.Go(.02);
            Is(v[0] < .025 && up && v[38] > .3 && x1 > .99 && x1 < 1 && f.Sends == 1 && about(f.SentAt, 4, .006), "first press: starts slowly, gets faster, full exactly after the filling time");
            f = new Fine(4, -75); f.Press(); f.Go(2); double y0 = f.X; f.Press(); v.Clear(); for (int i = 0; i < 39; i++) { f.Go(.1); v.Add(f.V); }
            int turns = 0; for (int i = 1; i < v.Count; i++) if (v[i] > 0 != v[i - 1] > 0) turns++;
            bool brakes = v[0] < .3125 && v[0] > v[1] && v[1] > v[2]; Is(brakes && about(v[5], -.1875, 1e-6) && turns == 2 && v[38] > .25 && f.Sends == 0, "press while it fills: brakes, turns round, runs back evenly, turns round once more");
            foreach (int fl in new[] { -100, -75, -50 })
            {
                f = new Fine(4, fl); f.Press(); f.Go(3); f.Press(); f.Go(.5); double even = -fl / 100.0 / 4, off = 0, from = f.X, at = f.T;
                for (int i = 0; i < 2; i++) { f.Press(); for (int k = 0; k < 10; k++) { f.Go(.03 + i * .005); off = Math.Max(off, Math.Abs(f.V + even)); } }
                double way = from - f.X, sec = f.T - at; f.Go(3.64); int n0 = f.Sends; f.Go(.02);
                Is(off < 1e-6 && about(way, even * sec, 1e-6) && f.PressJump < 1e-9 && n0 == 0 && f.Sends == 1, fl + " %: three quick presses, always runs back at exactly " + -fl + " % of the even filling speed, full 4 s after the last one");
            }
            f = new Fine(4, -75); f.Press(); f.Go(.5); for (int i = 0; i < 3; i++) { f.Press(); f.Go(.4); } Is(f.X == 0 && f.V == 0 && f.Low >= 0 && f.SpeedJump < .02, "empty before the presses end: comes to rest there, does not bounce");
            f = new Fine(4, -75); for (int i = 0; i < 5; i++) { f.Press(); if (i < 4) f.Go(i == 0 ? 2 : .1); } bool pv = f.S.Preview && f.S.Pick == 0; double mid = f.X, dim = 1; bool stands = mid > .1; for (int i = 0; i < 9; i++) { f.Go(.05); double l = f.S.LoadAlpha(f.T); stands &= f.X == mid && f.V == 0 && l < dim && f.S.RestAlpha(f.T) == 0; dim = l; } f.Go(.1); bool out1 = !f.S.Preview && f.X == 0 && f.S.LoadAlpha(f.T) == 0; f.Go(.4); Is(pv && stands && dim < .11 && out1 && f.S.RestAlpha(f.T) == 1 && !f.S.Moving(f.T) && f.Sends == 0, "back at the active profile: stops at once, only gets darker, gone after 0.5 s, then the full ring");
            bool full = false; foreach (double at in new[] { 3.5, 3.8, 3.9, 3.95, 3.99 }) { f = new Fine(4, -75); f.Press(); f.Go(at); f.Press(); f.Go(1); full |= f.High >= 1 || f.PlaceJump > .003 || f.Sends > 0; }
            Is(!full, "press just before full: never looks full without switching");
            foreach (double sec in new[] { 1.0, 4, 10 })
            {
                f = new Fine(sec, 0); f.Press(); f.Go(sec * .6); double p0 = f.X, low = 9; f.Press(); for (int i = 0; i < 60; i++) { double b = f.X; f.Go(sec / 100); low = Math.Min(low, f.X - b); } bool early = f.Sends == 0; f.Go(sec * .4 - .01); early &= f.Sends == 0 && f.X > .97; f.Go(.02);
                Is(low >= -1e-12 && early && f.Sends == 1 && about(f.SentAt, sec, .0051) && f.PressJump < 1e-9, "0 %, " + sec + " s: never runs back, fills up from there, full exactly after the filling time");
            }
            f = new Fine(4, 0); f.Press(); f.Go(2); f.Press(); f.Go(.5); double h0 = f.X; bool still = true; for (int i = 0; i < 6; i++) { f.Press(); f.Go(.3); still &= f.X == h0 && f.V == 0; } f.Go(3.69); Is(still && h0 < .55 && f.Sends == 0, "0 %: quick presses, the ring just stands there"); f.Go(.02); Is(f.Sends == 1 && about(f.SentAt, 4, .0051), "and is full 4 s after the last one");
            foreach (int fl in new[] { -1, 0, 1, 50, 100 }) foreach (double at in new[] { 3.6, 3.9, 3.99 })
            {
                f = new Fine(4, fl); f.Press(); f.Go(at); double b0 = f.X; for (int i = 0; i < 8; i++) { f.Press(); f.Go(.15); } double b1 = f.X; f.Go(3.83); bool e0 = f.Sends == 0 && f.High < 1; f.Go(.03);
                Is(e0 && b1 >= b0 - .01 && f.Sends == 1 && about(f.SentAt, 4, .0051), fl + " %, eight quick presses at " + b0.ToString("0.000") + ": never full before the switch, 4 s after the last press");
            }
            double apart = 0; for (int fl = -100; fl < 100; fl++) { var g1 = new Fine(4, fl); var g2 = new Fine(4, fl + 1); foreach (var g in new[] { g1, g2 }) { g.Press(); g.Go(3); g.Press(); } for (int i = 0; i < 38; i++) { g1.Go(.1); g2.Go(.1); apart = Math.Max(apart, Math.Abs(g1.X - g2.X)); } }
            Is(apart < .03, "from -100 to 100 % without a step: 1 % more or less moves the ring by " + apart.ToString("0.000") + " at most");
            foreach (int fl in new[] { -100, -75, 0, 50, 100 })
            {
                f = new Fine(4, fl); for (int i = 0; i < 5; i++) { f.Press(); if (i < 4) f.Go(i == 0 ? 3 : .1); } double x3 = f.X; bool b2 = f.S.Pick == 0 && f.S.Preview; double sec = 0; while (f.S.Preview && f.X == x3 && sec < 20) { f.Go(.05); sec += .05; } bool q2 = !f.S.Preview; f.Go(1);
                bool gone = f.S.LoadAlpha(f.T) == 0 && f.S.RestAlpha(f.T) == 1 && !f.S.Moving(f.T); f.Press(); f.Go(.1);
                Is(b2 && q2 && sec < .56 && gone && f.Sends == 0 && f.X < .01, fl + " %, back at the active profile: stays at " + x3.ToString("0.00") + ", gone after " + sec.ToString("0.0") + " s, nothing switched, the next press starts from empty");
            }
            f = new Fine(4, -100); f.Press(); f.Go(1); f.Press(); f.Go(.6); f.S.Flow = 0; f.Press(); f.Go(3.99); bool sw = f.Low >= 0 && f.Sends == 0; f.Go(.02); Is(sw && f.Sends == 1, "changed from -100 to 0 % while it runs back: comes to rest, full on time");
            f = new Fine(4, -100); f.Press(); f.Go(1); f.Press(); f.Go(.6); f.S.Flow = 100; f.Press(); f.Go(3.99); sw = f.Low >= 0 && f.Sends == 0; f.Go(.02); Is(sw && f.Sends == 1 && f.SpeedJump < .02, "changed from -100 to 100 % while it runs back: turns round softly, full on time");
            foreach (int fl in new[] { 10, 50, 100 }) foreach (double sec in new[] { 1.0, 4, 10 })
            {
                f = new Fine(sec, fl); f.Press(); f.Go(sec * .6); bool on = true; for (int i = 0; i < 3; i++) { f.Press(); for (int k = 0; k < 20; k++) { double b = f.X; f.Go(sec / 100); on &= f.X > b && f.V > 0; } }     // goes on over all presses, four profiles
                double left = 1 - f.X; f.Go(sec * .8 - .01); bool e0 = f.Sends == 0 && f.High < 1 && f.X > .97; f.Go(.02);
                Is(on && left > .15 && e0 && f.Sends == 1 && about(f.SentAt, sec, .0051) && f.PressJump < 1e-9 && f.SpeedJump * sec < .06, fl + " %, " + sec + " s: always goes on forwards, also at every press, never full too early, full exactly after the filling time");
            }
            f = new Fine(4, 100); f.Press(); f.Go(2); f.Press(); f.Go(.5); double v1 = f.V; f.Go(1.5); double v2 = f.V; f.Go(1.9); Is(about(v1, v2, .02) && about(v2, f.V, .02), "100 %: after a press the rest fills evenly (" + v1.ToString("0.000") + ", " + v2.ToString("0.000") + ", " + f.V.ToString("0.000") + " per second)");
            var rnd = new Random(11); double place = 0, speed = 0, press = 0, late = 0; bool wrong = false;
            for (int n = 0; n < 800; n++)
            {
                double sec = new[] { 1, 2, 3, 4, 10 }[rnd.Next(5)]; f = new Fine(sec, n < 300 ? rnd.Next(-20, 1) * 5 : n < 600 ? rnd.Next(1, 21) * 5 : new[] { -5, -1, 0, 1, 100 }[n % 5]); int taps = rnd.Next(1, 14);
                for (int i = 0; i < taps; i++) { f.Press(); f.Go(rnd.Next(1, 180) * .005 * Math.Min(sec, 3)); }
                bool none = taps % 5 == 0; f.Go(sec + .1); if (f.Sends != (none ? 0 : 1) || f.Low < 0 || f.High > 1) wrong = true;
                if (!none) late = Math.Max(late, Math.Abs(f.SentAt - sec)); place = Math.Max(place, f.PlaceJump * sec); speed = Math.Max(speed, f.SpeedJump * sec * Math.Min(1, .15 * sec / .4)); press = Math.Max(press, f.PressJump);
            }
            Is(!wrong && late < .0051, "800 random rounds, 1 to 10 s, -100 to 100 %: one switch at most, exactly one filling time after the last press, always between empty and full");
            Is(place < .012 && press < 1e-9 && speed < .06, "and neither place nor speed ever jumps (" + place.ToString("0.0000") + ", " + speed.ToString("0.000") + " in 5 ms)");
        }

        static void Rolling()
        {
            Console.WriteLine("Names while choosing");
            Func<string, Values> nm = x => new Values { Title = x }; Func<string, Values> mhz = x => new Values { Clock = x, Unit = "MHz", Large = true }; var rest = new Values { Clock = "210", Unit = "MHz", Volt = "0,681" };
            var c = new ValueView(); c.Set(10, rest, false, false); c.Set(20, nm("Boost"), true, false, 1); var h = c.Shifting(20.1); Is(h != null && h.Upper.Clock == "210" && h.Lower.Title == "Boost" && h.Part > .3 && h.Part < .9 && c.To(20.1) == 1 && c.Shifting(20.3) == null && !c.Moving(20.3) && c.Shown(20.3).Title == "Boost", "first press: the name pushes the readings out upwards, there after 0.3 s");
            c.Set(21, nm("Quiet"), true, false, -1); h = c.Shifting(21.1); Is(h.Upper.Title == "Quiet" && h.Lower.Title == "Boost", "lower clock: comes from above, like the arrow");
            c.Set(22, mhz("1350"), true, false, -1); h = c.Shifting(22.1); bool m1 = h.Upper.Clock == "1350" && h.Upper.Title == null && h.Lower.Title == "Quiet"; c.Set(23, mhz("1860"), true, false, 1); bool m2 = c.Shifting(23.1) == null && c.Clock(23.1) != null; c.Set(23.1, nm("Boost"), true, false, 1); h = c.Shifting(23.15); Is(m1 && m2 && h.UpperRoll != null && h.Upper.Clock == "1860", "profiles with and without a name mixed: the clock comes the same way, clock to clock still rolls, also into a name");
            c.Set(24, rest, false, false); Is(c.Shifting(24.1) == null && c.Shown(24.1).Title == "Boost" && c.From(24.1) > 0 && c.Shown(24.5).Clock == "210", "back at the active profile and ring empty: wiped, then the readings");
            c = new ValueView(); c.Set(10, nm("Boost"), true, false); c.Set(20, nm("Quiet"), true, true); Is(!c.Moving(20), "message or Afterburner off: no movement");
            var some2 = new[] { nm("Boost"), nm("Games"), nm("WWWWWWWWWWWW"), mhz("1350"), mhz("1935"), nm("Quiet") }; var rx = new Random(3); double most2 = 0; bool wrong2 = false;
            for (int n = 0; n < 300; n++)
            {
                c = new ValueView(); double tt = 100; c.Set(tt, rest, false, false); var last = rest;
                for (int i = 0; i < 8; i++)
                {
                    tt += rx.Next(2, 40) / 100.0; var p = c.Shifting(tt); last = some2[rx.Next(some2.Length)]; c.Set(tt, last, true, false, rx.Next(2) * 2 - 1); var q = c.Shifting(tt);
                    if (p != null && q != null) most2 = Math.Max(most2, p.Upper.Same(q.Upper) && p.Lower.Same(q.Lower) ? Math.Abs(p.Part - q.Part) : 9);
                    if (p != null && q == null) wrong2 = true;
                }
                wrong2 |= c.Moving(tt + .41) || !c.Shown(tt).Same(last);
            }
            Is(most2 < .001 && !wrong2, "300 random rounds of quick presses: goes on from what is visible, nothing queues up, there after 0.4 s");
            Func<Shift, Values, string> shot = (z, y) => { using (var b = Tile.Draw(new TileData { Pick = 1, Active = 3, Arrow = 1, RestAlpha = 0, V = y, Shift = z })) using (var ms = new System.IO.MemoryStream()) { b.Save(ms, System.Drawing.Imaging.ImageFormat.Bmp); return Convert.ToBase64String(ms.ToArray()); } };
            Is(shot(new Shift { Upper = nm("Boost"), Lower = nm("Games"), Part = 0 }, nm("Boost")) == shot(null, nm("Boost")), "starts exactly where the resting name stands");
            bool ring2 = true; using (var b0 = Tile.Draw(new TileData { Pick = 1, Active = 3, Arrow = 1, RestAlpha = 0, V = nm(" ") })) for (double q = .1; q < 1; q += .2) using (var b1 = Tile.Draw(new TileData { Pick = 1, Active = 3, Arrow = 1, RestAlpha = 0, V = nm("gjpqy"), Shift = new Shift { Upper = nm("WWWWWWWWWWWW"), Lower = rest, Part = q } })) for (int x = 0; x < 144; x++) for (int y = 0; y < 89; y++) ring2 &= b0.GetPixel(x, y) == b1.GetPixel(x, y);
            Is(ring2, "and never touches the ring");

            Console.WriteLine("Rolling digits");
            Func<string, Values> big = x => new Values { Clock = x, Unit = "MHz", Large = true };
            Func<Digit[], string> vis = d => d == null ? "rest" : string.Concat(d.Select(x => x.Part < .02 ? x.Upper : x.Part > .98 ? x.Lower : '~')).Trim();
            // The largest way of any digit between two moments, measured in lines. A character that is not there any more counts as a whole line.
            Func<Digit[], Digit[], double> hop = (a, b) => { double most = 0; for (int i = 0; i < 6; i++) { double best = 9; if (a[i].Upper == b[i].Upper && a[i].Lower == b[i].Lower) best = Math.Abs(a[i].Part - b[i].Part); if (a[i].Part < .001 && a[i].Upper == b[i].Lower) best = Math.Min(best, 1 - b[i].Part); if (a[i].Part < .001 && a[i].Upper == b[i].Upper) best = Math.Min(best, b[i].Part); most = Math.Max(most, best); } return most; };
            var w = new ValueView(); w.Set(10, big("1935"), true, false); w.Set(20, big("1860"), true, false); var ra = w.Clock(20.1);
            Is(vis(ra) == "1~~~" && ra[3].Upper == '8' && ra[3].Lower == '9' && ra[5].Upper == '0' && ra[5].Lower == '5' && w.Shown(20.1).Clock == "1860" && w.To(20.1) == 1, "next profile, lower: every digit rolls down on its own, the 1 stands still, no wiping");
            Is(vis(w.Clock(20.38)) == "rest" && !w.Moving(20.38), "after 0.4 s at rest");
            w.Set(21, big("1935"), true, false); ra = w.Clock(21.1); Is(ra[3].Upper == '8' && ra[3].Lower == '9' && ra[3].Part > ra[4].Part && ra[4].Part > ra[5].Part, "higher: rolls up, from left to right");
            w = new ValueView(); w.Set(10, big("1350"), true, false); w.Set(20, big("975"), true, false); ra = w.Clock(20.1); bool rb = ra[2].Lower == '1' && ra[2].Upper == ' '; w.Set(20.5, big("1350"), true, false); ra = w.Clock(20.6); Is(rb && ra[2].Upper == ' ' && ra[2].Lower == '1', "four digits to three and back: the first one rolls out and in");
            w = new ValueView(); w.Set(10, big("1935"), true, false); w.Set(20, big("1860"), true, false); var rc = w.Clock(20.12); w.Set(20.12, big("1350"), true, false); var rd = w.Clock(20.12); double r2 = hop(rc, rd); w.Set(20.2, big("1935"), true, false); bool r3 = w.Clock(20.2) != null; w.Set(20.6, big("1935"), true, false);
            Is(r2 < .001 && r3 && !w.Moving(20.6) && w.Shown(20.6).Clock == "1935", "pressed in the middle of it: goes on from what is visible, arrives just as fast (" + r2.ToString("0.00") + " lines)");
            var ro = new Random(5); var some = new[] { "1935", "1860", "1815", "1350", "975", "2100", "0", "109" }; double big1 = 0; bool late1 = false;
            for (int n = 0; n < 200; n++)
            {
                w = new ValueView(); double tt = 100; w.Set(tt, big("1815"), true, false); string now1 = "1815";
                for (int i = 0; i < 6; i++) { string was = now1; now1 = some[ro.Next(some.Length)]; tt += ro.Next(3, 45) / 100.0; var p = w.Clock(tt); w.Set(tt, big(now1), true, false); var q = w.Clock(tt); if (p != null && q != null) big1 = Math.Max(big1, hop(p, q)); }
                late1 |= w.Moving(tt + .38) || w.Shown(tt).Clock != now1;
            }
            Is(big1 < .35 && !late1, "200 random rounds of quick presses: no digit ever jumps (" + big1.ToString("0.00") + " lines), always there after 0.4 s");
            Func<string, string, Values> two = (x, y) => new Values { Clock = x, Unit = "MHz", Volt = y };
            w = new ValueView(); w.Set(10, two("1815", "0,825"), false, false); w.Set(20, two("1350", "0,725"), true, false); ra = w.Volt(20.1); Is(ra != null && ra[1].Upper == '0' && ra[2].Upper == ',' && ra[3].Part > 0 && ra[4].Part == 0 && w.Clock(20.1) != null && w.To(20.1) == 1, "with voltage in the preview: it rolls as well, comma and equal digits stand still");
            w.Set(20.5, two("1935", null), true, false); Is(w.Volt(20.55) == null && w.Clock(20.55) != null, "no voltage known: simply changes");
            w = new ValueView(); w.Set(10, two("225", "0,693"), false, false); w.Set(20, two("240", "0,700"), false, false); Is(!w.Moving(20), "a new reading does not roll");
            w = new ValueView(); w.Set(10, big("1815"), true, false); w.Set(20, new Values { Clock = "76", Unit = "%", Large = true }, true, false); Is(!w.Moving(20), "another unit: nothing rolls");
            Func<Digit[], System.Drawing.Bitmap> roll = d => Tile.Draw(new TileData { Pick = 4, Active = 3, Arrow = -1, RestAlpha = 0, V = big("1350"), RollClock = d });
            Func<double, Digit[]> at1350 = part => "  1350".Select(x => new Digit { Upper = x, Lower = ' ', Part = part }).ToArray();
            bool same = true, inside = true; using (var b0a = roll(null)) using (var b1a = roll(at1350(0))) using (var b2a = roll(at1350(.5))) using (var b3a = Tile.Draw(new TileData { Pick = 4, Active = 3, Arrow = -1, RestAlpha = 0, V = new Values { Title = " " } }))
                for (int x = 0; x < 144; x++) for (int y = 0; y < 144; y++) { var p = b0a.GetPixel(x, y); var q = b1a.GetPixel(x, y); same &= Math.Abs(p.R - q.R) + Math.Abs(p.G - q.G) + Math.Abs(p.B - q.B) < 40; if (y < 94) inside &= b2a.GetPixel(x, y) == b3a.GetPixel(x, y); }
            Is(same, "rolling digits end exactly where the resting ones stand"); Is(inside, "and never touch the ring");
        }

        static int Main(string[] args)
        {
            if (args.Length > 1 && args[0] == "--pictures") return Pictures.Make(args[1], args.Length > 2 && args[2] == "de");
            Console.WriteLine("Selection");
            // Times below: 3 s filling time, a tolerance of one frame.
            Func<double, double, bool> near = (a, b) => Math.Abs(a - b) < .002;
            var r = new Run(); r.Press(); double r0 = r.S.RestAlpha(r.T); r.Go(.1); double r1 = r.S.RestAlpha(r.T); r.Go(1.4);
            Is(r0 == 1 && r1 > .5 && r1 < .7 && r.S.RestAlpha(r.T) == 0 && r.S.Pick == 4 && near(r.F, .375) && r.Sent.Count == 0 && r.C.Active == 3, "one press: P4 selected, the full ring fades out, white ring starts slowly, 0.375 full after half the time, nothing switched");
            r.Go(1.4); Is(r.Sent.Count == 0, "2.9 s: still nothing"); r.Go(.2); Is(r.Sends == "4", "3 s: switched");
            r.Go(5); Is(r.Sends == "4" && r.C.Active == 4 && r.AtRest, "full: exactly one switch, confirmed, at rest again");

            r = new Run(); r.Press(); r.Go(.8); double h0 = r.F; r.Press(); double h1 = r.F; int hp = r.S.Pick; r.Go(2.9); int hn = r.Sent.Count; r.Go(.2);
            Is(h1 == h0 && hp == 1 && hn == 0 && r.Sends == "1", "press while it fills: number changes at once, ring goes on from there, switches 3 s after the last press");
            r = new Run(); r.Press(); r.Go(.8); r.Press(); r.Go(.4); double k0 = r.F; r.Press(); double k1 = r.F; int kp = r.S.Pick; r.Go(2.9); int kn = r.Sent.Count; r.Go(.2);
            Is(kp == 2 && k1 == k0 && kn == 0 && r.Sends == "2", "press again while it runs back: only the last pick is switched, 3 s after the last press");
            r = new Run(); r.C.Used = 31; r.Press(); r.Go(1.5); double m0 = r.F; for (int i = 0; i < 3; i++) { r.Press(); r.Go(.3); } double m1 = r.F; r.Go(2.6); int mn = r.Sent.Count; r.Go(.2);
            Is(m1 < m0 - .1 && mn == 0 && r.Sends == "2", "three quick presses: runs back over all of them, one switch, 3 s after the last press");
            r = new Run(); r.C.Used = 31; r.Press(); r.Go(.4); for (int i = 0; i < 8; i++) { r.Press(); r.Go(.1); } Is(r.F >= 0 && r.F < .04 && r.Sent.Count == 0, "many quick presses: at most back to empty");
            r = new Run(); r.Press(); r.Go(.2); r.Press(); r.Go(.2); r.Press(); int pick = r.S.Pick; r.Go(8);
            Is(pick == 2 && r.Sends == "2" && r.Jump < .5, "three quick presses from P3: 4, 1, 2, only P2 is switched");
            r = new Run(); r.Press(); r.Go(2.9); double b0 = r.F; r.Press(); r.Go(2.9); int before = r.Sent.Count; r.Go(5);
            Is(b0 > .95 && b0 < 1 && before == 0 && r.Sends == "1", "press just before full: only the new pick is switched");

            r = new Run(); for (int i = 0; i < 3; i++) { r.Press(); r.Go(i == 0 ? 1.2 : .2); }
            double c0 = r.F; r.Press(); double c1 = r.F; int cp = r.S.Pick; r.Go(.4); double c2 = r.F, c3 = r.S.RestAlpha(r.T); double c6 = 0; for (int i = 0; i < 20 && r.F > 0; i++) { r.Go(.1); if (r.F > 0) c6 = Math.Max(c6, r.S.RestAlpha(r.T)); } r.Go(.5); bool cr = r.AtRest; r.Go(8);
            Is(c1 == c0 && cp == 0 && c0 > 0 && c2 == c0 && c3 == 0 && c6 == 0 && cr && r.Sent.Count == 0 && r.C.Active == 3 && r.Jump < .5, "full round back to P3: ring stands still and fades out, then the full ring fades in, nothing is switched");
            r = new Run(); for (int i = 0; i < 4; i++) { r.Press(); if (i == 0) r.Go(1.5); } r.Go(.3); double d0 = r.F, d2 = r.S.LoadAlpha(r.T); r.Press(); double d1 = r.F; int dp = r.S.Pick; r.Go(.1); bool d3 = r.S.LoadAlpha(r.T) == 1; r.Go(2.8); int dn = r.Sent.Count; r.Go(.2);
            Is(d0 > 0 && d1 == d0 && d2 > 0 && d2 < 1 && d3 && dp == 4 && dn == 0 && r.Sends == "4", "press while it fades out at P3: bright again, goes on from there, switches 3 s after that press");
            r = new Run(); for (int i = 0; i < 4; i++) { r.Press(); if (i == 0) r.Go(.6); } r.Go(.8); double q0 = r.S.RestAlpha(r.T); r.Press();
            Is(q0 > 0 && q0 < 1 && r.S.RestAlpha(r.T) == q0 && r.F == 0, "press while the full ring fades in: it fades out again from there, no flash"); r.Go(8); Is(r.Sends == "4" && r.AtRest, "and P4 is switched");
            r = new Run(); r.S.FillSec = 10; r.Press(); r.Go(2.5); r.Press(); r.Go(9.9); int en = r.Sent.Count; r.Go(.3); Is(en == 0 && r.Sends == "1", "10 s filling time: the same, just slower, full after 10 s");

            Is(new Selection().Flow == -75 && new[] { "-100", "-15", "0", "5", "100" }.All(x => Selection.FlowFrom(x, "25") == double.Parse(x)), "flow of the ring: -75 % as standard, -100 to 100 % are taken over");
            Is(new[] { "", null, "abc", "-101", "101", "NaN", "Infinity", "True" }.All(x => Selection.FlowFrom(x, "") == -75 && Selection.FlowFrom("", x) == -75 && Selection.FlowFrom(x, "85") == -15), "missing or invalid: the standard, or what an older version had saved");
            Is(Selection.FlowFrom("", "0") == -100 && Selection.FlowFrom("", "25") == -75 && Selection.FlowFrom("", "100") == 0, "saved by an older version: means the same as before");

            r = new Run(); r.C.Used = 1 | 4 | 16; r.Press(); int a1 = r.S.Pick; r.Press(); int a2 = r.S.Pick; r.Press();
            Is(a1 == 5 && a2 == 1 && r.S.Pick == 0, "only P1, P3, P5 saved: 3, 5, 1, 3, empty ones are skipped");
            r = new Run(); r.C.Used = 4; r.Press(); bool cm = r.AtRest; r.Go(5); Is(cm && r.AtRest && r.Sent.Count == 0, "only one profile saved: nothing happens");
            r = new Run(); r.C.Used = 0; r.C.Active = 0; r.Press(); r.Go(5); Is(r.S.Pick == 0 && r.Sent.Count == 0, "no profile saved: nothing happens");
            r = new Run(); r.C.Active = 0; r.Press(); Is(r.S.Pick == 1, "other values on the card: starts with the first saved profile");

            r = new Run(); r.Press(); r.Go(1.5); r.C.Active = 2; r.Go(.1); bool gone = r.S.Pick == 0 && r.F > .3; r.Go(.2); gone &= r.S.LoadAlpha(r.T) > 0 && r.S.LoadAlpha(r.T) < 1; r.Go(8);
            Is(gone && r.AtRest && r.Sent.Count == 0 && r.C.Active == 2, "changed from outside while the ring fills: selection gone, nothing is switched");
            r = new Run(); r.Press(); r.Go(1.5); r.C.Active = 4; r.Go(8); Is(r.Sent.Count == 0 && r.S.HintText == "", "changed from outside to the selected one: fine, no second switch");
            r = new Run { Card = false }; r.Press(); r.Go(3.5); r.C.Active = 1; r.Go(1); Is(r.Sends == "4" && r.S.Pick == 0 && r.S.HintText == "", "changed from outside while waiting for the card: accepted");
            r = new Run { Delay = 2 }; r.Press(); r.Go(3.5); r.C.Active = 0; r.Go(.5); bool still = r.S.Pick == 4; r.Go(5); Is(still && r.C.Active == 4 && r.S.HintText == "", "half applied for a moment: keeps waiting");
            r = new Run { Card = false }; r.Press(); r.Go(3.4); r.Press(); r.Go(1); Is(r.S.Pick == 4 && r.Sends == "4", "press while it is being applied: ignored");
            r.Go(7.2); Is(r.S.Pick == 0 && r.S.HintText == "bad" && r.Sends == "4", "not applied: back to the real profile, short message"); r.Go(3); Is(r.S.HintText == "" && r.AtRest, "the message goes away");
            r = new Run { Card = false }; r.Press(); r.Go(3.6); r.C.Error = "host error"; r.Go(.1); Is(r.S.Pick == 0 && r.S.HintText == "host error", "host reports an error: shown at once");

            r = new Run(); r.C.Error = "old"; r.Press(); r.Go(3.5); r.C.Error = ""; r.Go(3); Is(r.C.Active == 4 && r.S.HintText == "", "an old error message does not stop a new switch");
            r = new Run { Card = false }; r.Press(); r.Go(3.4); r.C.Blocked = "busy"; r.Go(1.2); Is(r.S.Pick == 0 && r.S.HintText == "busy" && r.Sends == "4", "refused in the last moment: reason is shown, no second try");

            r = new Run(); r.C.Blocked = "PC locked"; r.Press(); r.Go(5); Is(r.Sent.Count == 0 && r.S.Pick == 0, "blocked: a press does nothing");
            r = new Run(); r.Press(); r.Go(2); r.C.Blocked = "PC locked"; r.Go(.1); Is(r.S.Pick == 0 && r.S.HintText == "PC locked", "blocked while the ring fills: selection gone"); r.C.Blocked = ""; r.Go(8); Is(r.Sent.Count == 0, "and it does not come back");
            r = new Run(); r.C.Active = -1; r.Press(); r.Go(5); Is(r.Sent.Count == 0 && r.S.Pick == 0, "card not readable: a press does nothing");
            var rnd = new Random(7); bool wrong = false; double worst = 0;
            for (int n = 0; n < 300; n++)
            {
                r = new Run(); int exp = 3, taps = rnd.Next(1, 12);
                for (int i = 0; i < taps; i++) { r.Press(); exp = exp % 4 + 1; r.Go(rnd.Next(0, 28) / 10.0); }
                r.Go(10); wrong |= r.C.Active != exp || r.Sent.Count != (exp == 3 ? 0 : 1) || !r.AtRest; worst = Math.Max(worst, r.Jump);
            }
            Is(!wrong, "300 random rounds of presses: always the last selection, never more than one switch");
            Is(worst < .07, "and the ring never jumps (largest step in 0.1 s: " + worst.ToString("0.000") + ")");

            Moves();

            Console.WriteLine("Rings");
            // Right and left end of the ring, half full: white on the right, only the dark track on the left.
            Func<TileData, int, System.Drawing.Color> dot = (d, x) => { using (var b = Tile.Draw(d)) return b.GetPixel(x, 48); };
            Func<System.Drawing.Color, string> col = x => x.R > 200 && x.G > 200 ? "white" : x.R > 200 && x.G < 110 ? "red" : x.R < 80 ? "dark" : "?";
            var boostRest = new TileData { Pick = 1, Active = 1, Boost = true, RingBoost = true }; var boostHalf = new TileData { Pick = 2, Active = 1, RingBoost = true, RestAlpha = 0, Progress = .5 };
            Is(col(dot(boostRest, 87)) == "red" && col(dot(boostRest, 9)) == "red", "boost active: full red ring");
            Is(col(dot(boostHalf, 87)) == "white" && col(dot(boostHalf, 9)) == "dark", "leaving boost: the filling ring is white");
            Func<TileData, string> jet = d => { using (var b = Tile.Draw(d)) { int red = 0, white = 0; for (int x = 42; x < 60; x++) for (int y = 36; y < 54; y++) { string c = col(b.GetPixel(x, y)); if (c == "red") red++; else if (c == "white") white++; } return red > 40 && white == 0 ? "red" : white > 40 && red == 0 ? "white" : red + "/" + white; } };
            var toBoost = new TileData { Pick = 1, Active = 3, Boost = true, RestAlpha = 0, Progress = .5 };
            Is(jet(toBoost) == "red" && col(dot(toBoost, 87)) == "white" && jet(boostHalf) == "white" && jet(boostRest) == "red", "jet has the colour of the shown profile at once, the filling ring stays white (" + jet(toBoost) + ", " + jet(boostHalf) + ")");
            Is(col(dot(new TileData { Pick = 1, Active = 3, Boost = true }, 9)) == "white" && col(dot(new TileData { Pick = 2, Active = 1, RingBoost = true }, 9)) == "red", "full ring has the colour of the profile on the card");
            Is(col(dot(new TileData { Pick = 3, Active = 3 }, 9)) == "white", "other profile active: full white ring");

            Console.WriteLine("Active profile");
            Func<double, string> curve = o =>
            {
                var by = new List<byte>(new byte[] { 0, 0, 2, 0, 3, 0, 0, 0, 0, 0, 0, 0 });
                foreach (var mv in new[] { 700f, 800f, 900f }) { by.AddRange(BitConverter.GetBytes(mv)); by.AddRange(BitConverter.GetBytes(1500f)); by.AddRange(BitConverter.GetBytes((float)o)); }
                return string.Concat(by.Select(x => x.ToString("X2")));
            };
            Func<int, int, string, string> prof = (slot, pl, vf) => "[Profile" + slot + "]\nFormat=2\nPowerLimit=" + pl + "\nThermalLimit=\nCoreClkBoost=100000\nVFCurve=" + vf + "\nMemClkBoost=0\nFanMode=1\nFanSpeed=50\n";
            var ps = Afterburner.Parse(("[Startup]\nPowerLimit=80\n" + prof(1, 100, curve(100)) + prof(3, 80, curve(0)) + prof(4, 80, curve(29)) + "[Profile5]\nFormat=2\nPowerLimit=\nVFCurve=\nFanMode=\n[PreSuspendedMode]\nPowerLimit=\n").Split('\n'));
            Is(string.Join(",", ps.Select(x => x.Slot)) == "1,3,4", "empty and missing profiles do not count");
            Func<int, double, CardSettings> card = (pl, off) => new CardSettings { Flags = 0x21c08, PowerLimit = pl, CoreBoost = 999000, CurveOffset = new[] { off, off, off }, FanAuto = true, FanSpeed = 50 };
            Is(Afterburner.Active(card(100, 100), ps, 0) == 1 && Afterburner.Active(card(80, 0), ps, 0) == 3 && Afterburner.Active(card(80, 29), ps, 0) == 4, "found by curve, power limit and memory");
            Is(Afterburner.Active(card(80, 10), ps, 0) == 3 && Afterburner.Active(card(80, 20), ps, 0) == 4, "rounded by the card: the nearest one wins");
            Is(Afterburner.Active(card(90, 0), ps, 0) == 0 && Afterburner.Active(card(80, 200), ps, 0) == 0, "own values: none");
            var fc = card(80, 0); fc.FanAuto = false; Is(Afterburner.Active(fc, ps, 0) == 3, "fan changed by hand: still P3");
            var tw = Afterburner.Parse((prof(1, 80, curve(0)) + prof(2, 80, curve(0))).Split('\n'));
            Is(Afterburner.Active(card(80, 0), tw, 2) == 2 && Afterburner.Active(card(80, 0), tw, 1) == 1, "two equal profiles: the one chosen last");
            var old = Afterburner.Parse("[Profile1]\nPowerLimit=100\nCoreClkBoost=100000\nMemClkBoost=0\n[Profile2]\nPowerLimit=100\nCoreClkBoost=150000\nMemClkBoost=0\n".Split('\n'));
            Is(Afterburner.Active(new CardSettings { Flags = 0x1c00, PowerLimit = 100, CoreBoost = 150000 }, old, 0) == 2, "card without a curve: found by the clock offset");
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            Is(Switcher.SafePlace(pf + @"\X\MSIAfterburner.exe") && !Switcher.SafePlace(@"C:\Users\Public\MSIAfterburner.exe") && !Switcher.SafePlace(pf + @"\..\Users\Public\a.exe"), "admin tasks only for an Afterburner in Program Files");

            Console.WriteLine("Saved clock and voltage");
            // Base 15 MHz per point; bump = far too steep from 862.5 to 893.75 mV, then back; the profile is flat behind cap.
            Func<int, int, bool, int, SavedProfile> saved = (cap, clock, bump, broken) =>
            {
                var q = new SavedProfile { CurveVolt = new double[127], CurveBase = new double[127], CurveOffset = new double[127] };
                for (int i = 0; i < 127; i++)
                {
                    double mv = 450 + i * 6.25, real = 1755 + (mv - 900) / 6.25 * 13.571, b = real;
                    if (bump && mv > 860 && mv < 899) b = 1705 + (mv - 862.5) / 6.25 * 60;
                    if (bump && mv > 901) b = 2065;
                    if (broken > 0 && mv > broken) b -= 200;
                    double eff = cap == 0 ? b + 100 : mv <= cap ? clock - (cap - mv) / 6.25 * 25 : clock - 15;
                    q.CurveVolt[i] = mv; q.CurveBase[i] = b; q.CurveOffset[i] = cap == 0 || mv > 901 ? eff - b : eff - real;
                }
                return q;
            };
            Func<SavedProfile, string> top = q => (q.Max.MHzText ?? "-") + "/" + (q.Max.VoltText(false) ?? "-");
            Is(top(saved(875, 1935, true, 0)) == "1935/0.875" && top(saved(850, 1860, true, 0)) == "1860/0.850" && top(saved(825, 1815, true, 0)) == "1815/0.825" && top(saved(725, 1350, true, 0)) == "1350/0.725", "highest clock and its voltage, also with a bump in the saved base curve: " + top(saved(875, 1935, true, 0)));
            Is(top(saved(850, 1905, false, 0)) == "1905/0.850", "clean base curve");
            Is(top(saved(0, 0, true, 0)) == "-/-" && top(saved(725, 1350, true, 600)) == "-/-" && top(new SavedProfile { CoreBoost = 100000 }) == "-/-", "no upper limit, broken curve, no curve at all: no number");
            Is(saved(875, 1935, true, 0).Max.PercentText(1770) == "109", "in percent of the original clock as well");
            r = new Run(); bool p0 = r.S.Preview; r.Press(); bool p1 = r.S.Preview; r.Go(3.2); bool p2 = r.S.Preview && r.C.Active == 3; r.Go(.5); Is(!p0 && p1 && p2 && !r.S.Preview && r.C.Active == 4, "saved values from the press until the card confirms, not only until the ring is full");
            r = new Run(); for (int i = 0; i < 4; i++) { r.Press(); if (i == 0) r.Go(.6); } bool p3 = r.S.Preview && r.S.Pick == 0; r.Go(.4); p3 &= r.S.Preview; r.Go(.2); Is(p3 && !r.S.Preview, "back at the active profile: saved values while the ring fades out, then live again");
            r = new Run(); r.Press(); r.Go(1); r.C.Active = 2; r.Go(.1); Is(!r.S.Preview, "changed from outside: live at once");

            Console.WriteLine("Preview and measured values");
            var saved1 = new Values { Clock = "1935", Unit = "MHz", Large = true }; var live1 = new Values { Clock = "225", Unit = "MHz", Volt = "0,693" }; var live2 = new Values { Clock = "240", Unit = "MHz", Volt = "0,700" };
            var w = new ValueView(); w.Set(10, live1, false, false); Is(w.Shown(10).Clock == "225" && w.From(10) == 0 && w.To(10) == 1 && !w.Moving(10), "first picture: at once");
            w.Set(11, live2, false, false); Is(w.Shown(11).Clock == "240" && !w.Moving(11), "new reading: simply changes");
            w = new ValueView(); w.Set(10, saved1, true, false); w.Set(20, live1, false, false); bool o1 = w.Shown(20).Large && w.From(20) == 0 && w.To(20) == 1; w.Set(20.15, live2, false, false); bool o2 = w.Shown(20.15).Large && near(w.From(20.15), .5) && w.To(20.15) == 1;
            w.Set(20.45, live2, false, false); bool o3 = w.Shown(20.45).Clock == "240" && w.From(20.45) == 0 && near(w.To(20.45), .5); w.Set(20.61, live2, false, false); Is(o1 && o2 && o3 && w.To(20.61) == 1 && !w.Moving(20.61), "applied: the saved clock is wiped away from left to right in 0.3 s, then the readings appear the same way");
            w = new ValueView(); w.Set(10, live1, false, false); w.Set(20, saved1, true, false); w.Set(20.1, new Values { Clock = "1860", Large = true }, true, false); Is(w.Shown(20.1).Clock == "225" && w.Shown(20.4).Clock == "1860" && near(w.To(20.45), .5), "next profile during the wipe: the newest one appears, nothing starts again");
            w.Set(20.45, live2, false, false); Is(w.Shown(20.45).Clock == "1860" && w.From(20.45) == 0 && near(w.To(20.45), .5) && near(w.To(20.7), .5) && w.Shown(20.8).Clock == "240", "back in the middle of it: goes on from there, no jump");
            w = new ValueView(); w.Set(10, saved1, true, false); w.Set(20, live1, false, true); Is(!w.Moving(20) && w.Shown(20).Clock == "225", "message or Afterburner off: no movement");
            w = new ValueView(); w.Set(10, new Values { Clock = "1935", Unit = "MHz", Volt = "0,875" }, true, false); w.Set(20, new Values { Clock = "1935", Unit = "MHz", Volt = "0,875" }, false, false); Is(!w.Moving(20), "saved maximum before and after switching, same text: nothing moves");

            Rolling();

            Console.WriteLine("Arrow");
            Func<double, CardState> clk = x => new CardState { MHz = x };
            Is(MarkView.Compare(clk(1770), clk(1350)) == -1 && MarkView.Compare(clk(1350), clk(1935)) == 1 && MarkView.Compare(clk(1770), clk(1770.3)) == 0, "lower, higher, the same clock");
            Is(MarkView.Compare(clk(1770), new CardState()) == 0 && MarkView.Compare(new CardState(), clk(1770)) == 0 && MarkView.Compare(new CardState(), new CardState()) == 0, "a clock that cannot be read: no arrow");
            var mark = new MarkView(); mark.Set(10, 0, 3, false, false); bool mk0 = mark.Slide(10) == 1 && !mark.Moving(10);
            mark.Set(20, -1, 4, false, false); bool mk1 = mark.Arrow == -1 && mark.OldArrow == 0 && mark.Direction == -1 && mark.Slide(20) > .2 && mark.Slide(20) < .5 && mark.Slide(20.1) > mark.Slide(20) && mark.Moving(20.3) && mark.Slide(20.36) == 1 && !mark.Moving(20.36); mark.Set(20.5, -1, 4, false, false); mk1 &= !mark.Moving(20.5);
            Is(mk0 && mk1, "press: the arrow pushes the jet out within 0.35 s, then rests");
            mark.Set(21, 1, 1, true, false); bool mk2 = mark.OldArrow == -1 && mark.Direction == 1 && mark.Moving(21); mark.Set(22, -1, 2, false, false); mark.Set(23, -1, 3, false, false); Is(mk2 && mark.OldArrow == -1 && mark.Moving(23), "every press moves, also twice in the same direction");
            mark.Set(24, 0, 3, false, false); Is(mark.Arrow == 0 && mark.OldArrow == -1 && mark.Direction == -1 && mark.Moving(24), "loaded or back: the jet returns");
            mark = new MarkView(); mark.Set(10, 0, 3, false, false); mark.Set(20, 0, 1, true, false); Is(!mark.Moving(20), "no arrow: the jet stays and nothing moves");
            Func<TileData, string> kind = d => { using (var b = Tile.Draw(d)) { int gn = 0, rd = 0, wh = 0; for (int x = 14; x < 83; x++) for (int y = 14; y < 81; y++) { var c = b.GetPixel(x, y); if (c.G > 180 && c.R < 90) gn++; else if (c.R > 230 && c.G < 90) rd++; else if (c.R > 230 && c.B > 230) wh++; } return (gn > 300 ? "green " : "") + (rd > 600 ? "red " : "") + (wh > 200 ? "white " : ""); } };
            Is(kind(new TileData { Pick = 2, Active = 4, Arrow = 1, RestAlpha = 0 }) == "green " && kind(new TileData { Pick = 4, Active = 3, Arrow = -1, RestAlpha = 0 }) == "red " && kind(new TileData { Pick = 3, Active = 3, RestAlpha = 0 }) == "white ", "up is green, down is red, no jet behind it");
            Func<TileData, string> text = d => { using (var b = Tile.Draw(d)) { long R = 0, G = 0, n = 0; for (int x = 93; x < 140; x++) for (int y = 30; y < 62; y++) { var c = b.GetPixel(x, y); if (Math.Max(c.R, c.G) > 140) { R += c.R; G += c.G; n++; } } return n < 100 ? "none" : R / n > 235 && G / n > 235 ? "white" : R / n > 235 && G / n < 90 ? "red" : R / n - G / n > 45 && G / n > 90 ? "reddish" : R == G ? "grey" : R / n + "/" + G / n; } };
            Is(text(new TileData { Pick = 1, Active = 3, Boost = true, Arrow = 1 }) == "reddish" && text(boostRest) == "red" && text(new TileData { Pick = 4, Active = 3, Arrow = -1 }) == "grey" && text(new TileData { Pick = 3, Active = 3 }) == "white", "number: boost reddish grey, then red; the others grey, then white (" + text(new TileData { Pick = 1, Active = 3, Boost = true, Arrow = 1 }) + ", " + text(boostRest) + ")");

            Console.WriteLine("Names");
            var nv = new IntroView(); nv.Start(10, "", saved1, true); bool n0 = !nv.Active(10) && nv.Shown(10, live1).Clock == "225" && nv.Flip(10) == 1; nv.Start(10, null, saved1, true); Is(n0 && !nv.Active(10), "no name: nothing extra happens");
            nv.Start(20, "Boost", saved1, true); bool n1 = nv.Shown(20, live1).Title == "Boost" && nv.Before(20, live1).Clock == "1935" && nv.Flip(20) == 0 && near(nv.Flip(20.45), .5), n2 = nv.Shown(21.5, live1).Title == "Boost" && nv.Flip(20.91) == 1 && nv.Flip(22.3) == 1;
            bool n3 = nv.Shown(22.5, live2).Clock == "240" && nv.Before(22.5, live2).Title == "Boost" && nv.Flip(22.5) < .2 && nv.Active(23.2) && !nv.Active(23.31) && nv.Shown(23.31, live2).Clock == "240" && nv.Flip(23.31) == 1 && nv.Alpha(22.5) == 1;
            Is(n1 && n2 && n3, "clock while choosing: once the name, within 0.9 s, it stays 1.5 s, then the values");
            var title = new Values { Title = "Boost" }; var full1 = new Values { Clock = "1935", Unit = "MHz", Volt = "0,875" }; nv.Start(30, "Boost", title, true); Func<double, string> at = x => { var q = nv.Shown(x, full1); return q.Title ?? q.Clock + q.Unit + (q.Large ? "" : q.Volt); };
            string all1 = full1.Clock + full1.Unit + full1.Volt, seen = ""; for (double x = 30; x < 36; x += .01) if (!seen.EndsWith(at(x) + ">")) seen += at(x) + ">";
            Is(seen == "1935MHz>" + full1.Volt + "V>" + all1 + ">" && nv.Before(30, full1).Title == "Boost", "name while choosing: the clock alone, the voltage alone, both together, nothing twice (" + seen + ")");
            bool fade = nv.Alpha(34.1) == 1 && nv.Flip(32.2) < .2 && nv.Alpha(34.35) < 1 && at(34.35) == full1.Volt + "V" && nv.Alpha(34.499) < .01 && nv.Alpha(34.51) < .05 && at(34.51) == all1 && nv.Flip(34.4) == 1 && nv.Alpha(34.8) > .7 && !nv.Active(34.91) && nv.Alpha(34.91) == 1; double most3 = 0; for (double x = 30; x < 36; x += .1) most3 = Math.Max(most3, Math.Abs(nv.Alpha(x) - nv.Alpha(x + .1)));
            Is(fade && most3 < .35, "the voltage fades out, both fade in, soft at ten pictures per second");
            nv.Start(40, "Boost", title, false); Is(nv.Shown(40.1, live1).Clock == "225" && nv.Before(40.1, live1).Title == "Boost" && nv.Active(40.8) && !nv.Active(40.91), "no voltage: the clock turns in and stays, no further step");
            nv.Start(50, "Boost", title, true); bool sd = nv.Standing(50.1, saved1).Title == "Boost" && nv.Standing(50.8, saved1).Clock == "1935" && nv.Standing(53.5, saved1).Unit == "V"; nv.Cancel(); Is(sd && !nv.Active(50.1) && nv.Shown(50.1, saved1).Clock == "1935" && nv.Flip(50.1) == 1 && nv.Alpha(50.1) == 1, "pressed in between: gone at once, the selection goes on from what stands there");
            var vw = new ValueView(); vw.Put(new Values { Clock = "0,850", Unit = "V", Large = true }); vw.Set(60, new Values { Clock = "1350", Unit = "MHz", Large = true }, true, false, -1); var sh = vw.Shifting(60.1); Is(sh != null && sh.Lower.Unit == "V" && sh.Upper.Clock == "1350", "from the voltage alone to a clock: pushed out, the digits do not roll into each other");
            Func<double, int> light = al => { using (var b = Tile.Draw(new TileData { Pick = 1, Active = 1, V = full1, Alpha = al })) { int s = 0; for (int x = 0; x < 144; x++) for (int y = 90; y < 144; y++) s += b.GetPixel(x, y).R; return s; } }; Is(light(1) > light(.5) && light(.5) > 0 && light(0) < light(1) / 100, "faded out: nothing left of the text");
            bool n4 = true; for (double f = 0; f <= 1; f += .01) for (double x = 0; x <= 1; x += .05) { double o = IntroView.Width(f, x, false), z = IntroView.Width(f, x, true); n4 &= o >= 0 && o <= 1 && z >= 0 && z <= 1 && Math.Min(o, z) < .001; }
            Is(n4 && IntroView.Width(0, .1, false) == 1 && near(IntroView.Width(1, .9, true), 1) && IntroView.Width(.4, .1, true) > IntroView.Width(.4, .9, true), "each character closes before the new one opens, left ones first");
            r = new Run(); r.Press(); r.Go(2); bool n5 = r.S.Applied == 0; r.Go(2); n5 &= r.S.Applied == 1; r.Press(); r.Go(.5); r.C.Active = 2; r.Go(4); Is(n5 && r.S.Applied == 1, "counts only switches that the card has confirmed");
            Func<string, string> fits = x => { using (var b = Tile.Draw(new TileData { Pick = 1, Active = 1, V = new Values { Title = x } })) { int first = 144, last = -1, high = 144, low = -1; for (int i = 0; i < 144; i++) for (int j = 92; j < 144; j++) if (b.GetPixel(i, j).R > 90) { first = Math.Min(first, i); last = Math.Max(last, i); high = Math.Min(high, j); low = Math.Max(low, j); } return last < 0 ? "empty" : first >= 2 && last <= 141 && high >= 94 && low <= 142 && Math.Abs(first - (143 - last)) <= 8 ? "ok" : first + "-" + last + "/" + low; } };
            var titles = new[] { "Boost", "Games", "Standard", "Quiet", "WWWWWWWWWWWW", "Größe Äpfel", "1", "gjpqy" }.Select(fits).ToArray(); Is(titles.All(x => x == "ok"), "names of 1 to 12 characters fit and stand in the middle (" + string.Join(", ", titles.Distinct()) + ")");

            // Fixed columns: the right end of the digits and the left end of the unit do not depend on the number.
            Func<Values, int, int, string> ends = (z, y0, y1) =>
            {
                using (var b = Tile.Draw(new TileData { Pick = 3, Active = 3, V = z }))
                {
                    Func<int, bool> lit = x => { for (int y = y0; y < y1; y++) { var c = b.GetPixel(x, y); if (c.R + c.G + c.B > 240) return true; } return false; };
                    int l = 91, u = 93, first = 0, room = z.Large ? 11 : 8; /* a "1" is centred in its room */ while (l > 0 && !lit(l)) l--; while (u < 143 && !lit(u)) u++; while (first < 143 && !lit(first)) first++;
                    return first < 1 || lit(143) ? "cut off" : 92 - l > room ? "gap " + (92 - l) : u == 95 || u == 96 ? "ok" : "unit at " + u;
                }
            };
            var many = new[] { "210", "225", "1350", "1935", "2888" }.Select(x => ends(new Values { Clock = x, Unit = "MHz", Volt = "0,681" }, 92, 115)).Concat(new[] { "0,681", "0,725", "0,875", "1,100" }.Select(x => ends(new Values { Clock = "210", Unit = "MHz", Volt = x }, 117, 140))).ToArray();
            Is(many.All(x => x == "ok"), "digits end and units begin at the same place for every number (" + string.Join(", ", many.Distinct()) + ")");
            Func<string, string, bool> onlyLast = (x, y) => { using (var a = Tile.Draw(new TileData { V = new Values { Clock = x, Unit = "MHz" } })) using (var b = Tile.Draw(new TileData { V = new Values { Clock = y, Unit = "MHz" } })) { for (int i = 0; i < 144; i++) if (i < 76 || i > 93) for (int j = 90; j < 118; j++) if (a.GetPixel(i, j) != b.GetPixel(i, j)) return false; return true; } };
            Is(onlyLast("1938", "1931") && onlyLast("210", "215"), "last digit changes: nothing else on the line moves");
            var big = new[] { "210", "1350", "1935", "2888" }.Select(x => ends(new Values { Clock = x, Unit = "MHz", Large = true }, 92, 140)).ToArray(); Is(big.All(x => x == "ok"), "the same for the large number (" + string.Join(", ", big.Distinct()) + ")");

            Console.WriteLine("Clock in percent");
            var pc = new CardState { MHz = 1815 };
            Is(pc.PercentText(1770) == "103" && pc.PercentText(1815) == "100" && new CardState { MHz = 210 }.PercentText(1770) == "12", "rounded, more than 100 % possible");
            Is(pc.PercentText(0) == null && pc.PercentText(-5) == null && pc.PercentText(double.NaN) == null && pc.PercentText(1e9) == null && new CardState().PercentText(1770) == null, "no or senseless original clock, no reading: no percent");

            Console.WriteLine("Host interface");
            string name = @"Local\GpuProfileSwitchTest." + Guid.NewGuid().ToString("N");
            using (var h = new HostWriter(name))
            {
                bool v0 = h.Visible;
                using (new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset, name + ".Visible"))
                {
                    bool v1 = h.Visible, w1 = h.Write(new CardState { Active = 4, Used = 15, Boost = 1, MHz = 1350, Volt = .7751, Blocked = "läuft" }), w2 = h.Write(new CardState { Active = 4, Used = 15, Boost = 1, MHz = 1350.2, Volt = .7749, Blocked = "läuft" });
                    var s = HostReader.Read(name);
                    Is(!v0 && v1 && w1 && !w2 && s != null && s.Active == 4 && s.Used == 15 && s.Boost == 1 && s.MHzText == "1350" && s.VoltText(true) == "0,775" && s.Blocked == "läuft", "state arrives, signal only on a visible change");
                }
                Is(!h.Visible && HostReader.Ask(name, 2) && h.Request.WaitOne(0) && h.TakeRequest() == 2 && h.TakeRequest() == 0, "a request arrives exactly once");
            }
            Is(!HostReader.Present(name) && HostReader.Read(name) == null, "host closed: gone at once");
            Console.WriteLine(bad == 0 ? "All " + all + " checks passed." : bad + " of " + all + " checks FAILED.");
            return bad;
        }
    }
}
