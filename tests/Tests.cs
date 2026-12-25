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
            public Selection S = new Selection(); public CardState C = new CardState { Active = 3, Used = 15 };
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
                    if (S.Pick != 0 || !S.Moving(T)) last = S.Ring(T) >= 1 || S.Ring(T) == 0 ? -1 : last; if (last >= 0) Jump = Math.Max(Jump, Math.Abs(S.Ring(T) - last)); last = S.Ring(T);
                }
            }
            public string Sends { get { return string.Join(",", Sent); } }
        }

        static int Main(string[] args)
        {
            if (args.Length > 1 && args[0] == "--pictures") return Pictures.Make(args[1], args.Length > 2 && args[2] == "de");
            Console.WriteLine("Selection");
            // Times below: 3 s filling time, a tolerance of one frame.
            Func<double, double, bool> near = (a, b) => Math.Abs(a - b) < .002;
            var r = new Run(); r.Press(); double r0 = r.S.RestAlpha(r.T); r.Go(.1); double r1 = r.S.RestAlpha(r.T); r.Go(1.4);
            Is(r0 == 1 && r1 > .5 && r1 < .7 && r.S.RestAlpha(r.T) == 0 && r.S.Pick == 4 && near(r.F, .5) && r.Sent.Count == 0 && r.C.Active == 3, "one press: P4 selected, the full ring fades out, white ring half full after 1.5 s, nothing switched");
            r.Go(1.4); Is(r.Sent.Count == 0, "2.9 s: still nothing"); r.Go(.2); Is(r.Sends == "4", "3 s: switched");
            r.Go(5); Is(r.Sends == "4" && r.C.Active == 4 && r.AtRest, "full: exactly one switch, confirmed, at rest again");

            r = new Run(); r.Press(); r.Go(.8); double h0 = r.F; r.Press(); double h1 = r.F; int hp = r.S.Pick; r.Go(.7); double h2 = r.F; r.Go(.3); double h3 = r.F; r.Go(1.9); int hn = r.Sent.Count; r.Go(.2);
            Is(near(h0, .8 / 3) && h1 == h0 && hp == 1 && h2 == h0 && near(h3, 1 / 3.0) && hn == 0 && r.Sends == "1", "press at a quarter: number changes at once, ring stands still for 0.8 s, goes on from there, switches 3 s after the last press");
            r = new Run(); r.Press(); r.Go(.8); r.Press(); r.Go(.4); r.Press(); r.Go(.4); double k1 = r.F; int kp = r.S.Pick; r.Go(.3); double k2 = r.F; r.Go(.2); double k3 = r.F; r.Go(2); int kn = r.Sent.Count; r.Go(.2);
            Is(kp == 2 && near(k1, .8 / 3) && k2 == k1 && k3 > k2 && kn == 0 && r.Sends == "2", "press again while it stands still: the pause starts again, only the last pick is switched, 3 s after the last press");
            r = new Run(); r.Press(); r.Go(.2); r.Press(); r.Go(.2); r.Press(); int pick = r.S.Pick; r.Go(8);
            Is(pick == 2 && r.Sends == "2" && r.Jump < .5, "three quick presses from P3: 4, 1, 2, only P2 is switched");
            r = new Run(); r.Press(); r.Go(2.9); double b0 = r.F; r.Press(); r.Go(2.8); double b1 = r.F; int before = r.Sent.Count; r.Go(5);
            Is(b0 > .95 && b1 == b0 && before == 0 && r.Sends == "1", "press just before full: ring waits at " + b0.ToString("0.00") + ", only the new pick is switched");

            r = new Run(); for (int i = 0; i < 3; i++) { r.Press(); r.Go(i == 0 ? 1.2 : .2); }
            double c0 = r.F; r.Press(); double c1 = r.F; int cp = r.S.Pick; r.Go(.6); double c2 = r.F, c3 = r.S.RestAlpha(r.T); r.Go(.5); double c4 = r.F; r.Go(.2); double c5 = r.F, c6 = r.S.RestAlpha(r.T); r.Go(.4); bool cr = r.AtRest; r.Go(8);
            Is(near(c0, .4) && c1 == c0 && cp == 0 && near(c2, .2) && c3 == 0 && c4 > 0 && c4 < .05 && c5 == 0 && c6 > 0 && c6 < 1 && cr && r.Sent.Count == 0 && r.C.Active == 3 && r.Jump < .5, "full round back to P3: ring runs back in the 1.2 s it had filled, the full ring fades in, nothing is switched");
            r = new Run(); for (int i = 0; i < 4; i++) { r.Press(); if (i == 0) r.Go(1.5); } r.Go(.6); double d0 = r.F; r.Press(); double d1 = r.F; int dp = r.S.Pick; r.Go(.8); double d2 = r.F; r.Go(.3); double d3 = r.F; r.Go(1.8); int dn = r.Sent.Count; r.Go(.2);
            Is(near(d0, .3) && d1 == d0 && dp == 4 && d2 == d0 && d3 > d2 && dn == 0 && r.Sends == "4", "press while it runs back: stops there, waits, goes on, switches 3 s after that press");
            r = new Run(); for (int i = 0; i < 4; i++) { r.Press(); if (i == 0) r.Go(.6); } r.Go(.8); double q0 = r.S.RestAlpha(r.T); r.Press();
            Is(q0 > 0 && q0 < 1 && r.S.RestAlpha(r.T) == q0 && r.F == 0, "press while the full ring fades in: it fades out again from there, no flash"); r.Go(8); Is(r.Sends == "4" && r.AtRest, "and P4 is switched");
            r = new Run(); r.S.FillSec = 10; r.Press(); r.Go(2.5); r.Press(); r.Go(2.4); double e1 = r.F; r.Go(7.5); int en = r.Sent.Count; r.Go(.3); Is(near(e1, .25) && en == 0 && r.Sends == "1", "10 s filling time: the same, 2.5 s standing still, full after 10 s");

            r = new Run(); r.C.Used = 1 | 4 | 16; r.Press(); int a1 = r.S.Pick; r.Press(); int a2 = r.S.Pick; r.Press();
            Is(a1 == 5 && a2 == 1 && r.S.Pick == 0, "only P1, P3, P5 saved: 3, 5, 1, 3, empty ones are skipped");
            r = new Run(); r.C.Used = 4; r.Press(); bool cm = r.AtRest; r.Go(5); Is(cm && r.AtRest && r.Sent.Count == 0, "only one profile saved: nothing happens");
            r = new Run(); r.C.Used = 0; r.C.Active = 0; r.Press(); r.Go(5); Is(r.S.Pick == 0 && r.Sent.Count == 0, "no profile saved: nothing happens");
            r = new Run(); r.C.Active = 0; r.Press(); Is(r.S.Pick == 1, "other values on the card: starts with the first saved profile");

            r = new Run(); r.Press(); r.Go(1.5); r.C.Active = 2; r.Go(.1); bool gone = r.S.Pick == 0 && r.F > .4; r.Go(.2); gone &= r.S.LoadAlpha(r.T) > 0 && r.S.LoadAlpha(r.T) < 1; r.Go(8);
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
            Is(worst < .035, "and the ring never jumps (largest step in 0.1 s: " + worst.ToString("0.000") + ")");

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
            r = new Run(); for (int i = 0; i < 4; i++) { r.Press(); if (i == 0) r.Go(.6); } bool p3 = r.S.Preview && r.S.Pick == 0; r.Go(.5); p3 &= r.S.Preview; r.Go(.3); Is(p3 && !r.S.Preview, "back at the active profile: saved values while the ring runs back, then live again");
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
