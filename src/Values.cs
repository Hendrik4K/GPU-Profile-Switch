using System;
using System.Collections.Generic;
using System.Globalization;

namespace GpuProfileSwitch
{
    // What stands below the jet: clock and voltage, or the clock alone and large.
    struct Values
    {
        public string Clock, Unit, Volt; public bool Large;
        public string Title;                    // instead of all that: the name of the profile, large and white
        public bool Same(Values o) { return Clock == o.Clock && Unit == o.Unit && Volt == o.Volt && Large == o.Large && Title == o.Title; }
    }

    // The way from the saved values of a selected profile to the measured ones and back: the old text is wiped away from left
    // to right, then the new one appears the same way. From one selected profile to the next every digit rolls on its own, see
    // RollView. If one of both is a name, the whole text is pushed out in the direction of the arrow, see Shift. A new reading simply
    // changes, and nothing moves when both texts are the same.
    // No drawing and no clock of its own, like Selection.
    sealed class ValueView
    {
        public const double WipeSec = .3;       // each way; three pictures
        readonly RollView clock = new RollView(), volt = new RollView();
        Strip<Values> text;
        Values old, cur; bool preview, known; double t0 = double.NegativeInfinity, end = 1;

        public void Set(double now, Values v, bool isPreview, bool atOnce, int direction = 1)
        {
            if (atOnce || !known) { t0 = double.NegativeInfinity; text = null; }
            else if (isPreview && !Leaving(now) && !v.Same(cur) && (v.Title != cur.Title || cur.Unit == "V" || text != null && text.Moving(now)))
            {
                if (text == null || !text.Target.Same(cur)) text = new Strip<Values>(cur);
                text.Go(now, 0, v, direction >= 0);
            }
            else if (isPreview && !Leaving(now) && v.Large == cur.Large && v.Unit == cur.Unit) { clock.Set(now, cur.Clock, v.Clock); if (!v.Large) volt.Set(now, cur.Volt, v.Volt); }
            else if (isPreview != preview && !Leaving(now) && !v.Same(cur)) { end = To(now); old = cur; t0 = now; }
            cur = v; preview = isPreview; known = true;
        }

        bool Leaving(double now) { return now < t0 + WipeSec; }
        public Values Shown(double now) { return Leaving(now) ? old : cur; }
        // The visible part, 0 = left end, 1 = right end.
        public double From(double now) { return Leaving(now) ? (now - t0) / WipeSec : 0; }
        public double To(double now) { return Leaving(now) ? end : now < t0 + 2 * WipeSec ? (now - t0) / WipeSec - 1 : 1; }
        public bool Moving(double now) { return now < t0 + 2 * WipeSec || Clock(now) != null || Volt(now) != null || Shifting(now) != null; }
        // What stands there without any movement, for the next Set: the name that is shown after a switch.
        public void Put(Values v) { cur = v; preview = false; known = true; t0 = double.NegativeInfinity; text = null; }
        // Two texts on their way, null = there is only one.
        public Shift Shifting(double now)
        {
            if (text == null || !text.Moving(now) || !text.Target.Same(Shown(now))) return null;
            double p = text.Pos(now); int u = (int)Math.Floor(p); var a = text.Char(u); var b = text.Char(u + 1);
            return new Shift { Upper = a, Lower = b, Part = p - u, UpperRoll = clock.At(now, a.Clock), LowerRoll = clock.At(now, b.Clock) };
        }
        // The rolling digits of the text that is shown, null = they stand still.
        public Digit[] Clock(double now) { return clock.At(now, Shown(now).Clock); }
        public Digit[] Volt(double now) { return Shown(now).Large ? null : volt.At(now, Shown(now).Volt); }
    }

    // The text of one profile pushes out that of another: Upper is Part of the way above its place, Lower comes behind it.
    sealed class Shift { public Values Upper, Lower; public double Part; public Digit[] UpperRoll, LowerRoll; }

    // Things that stand below each other and move past a window: single digits, or whole texts. With another press in between it
    // goes on from what is visible, always in the same short time. Only the two visible ones have to be kept.
    sealed class Strip<T>
    {
        public const double RollSec = .3, Lead = .05;       // Lead: from rest the first picture already shows a part of it
        readonly Dictionary<int, T> items = new Dictionary<int, T>(); double from, t0; int to;
        public Strip(T c) { items[0] = c; t0 = double.NegativeInfinity; }
        public T Target { get { return items[to]; } }
        public double Pos(double now) { double x = Math.Max(0, Math.Min(1, (now - t0) / RollSec)); return x >= 1 ? to : from + (to - from) * (1 - (1 - x) * (1 - x)); }
        public bool Moving(double now) { return from != to && now < t0 + RollSec; }
        public T Char(int i) { T c; return items.TryGetValue(i, out c) ? c : default(T); }
        bool Is(int i, T c) { T x; return items.TryGetValue(i, out x) && EqualityComparer<T>.Default.Equals(x, c); }
        public void Go(double now, double wait, T c, bool up)
        {
            if (Is(to, c)) return;
            double pos = Pos(now); int upper = (int)Math.Floor(pos), lower = (int)Math.Ceiling(pos), next = up ? lower + 1 : upper - 1;
            if (Is(up ? lower : upper, c)) next = up ? lower : upper; else if (Is(up ? upper : lower, c)) next = up ? upper : lower;
            t0 = Moving(now) ? now : now - Lead + wait; items[next] = c; from = pos; to = next;
        }
    }

    // One place of a rolling number: Upper is Part of a line above its place, Lower comes one line behind it.
    struct Digit { public char Upper, Lower; public double Part; }

    // Rolls a number to the next one, every digit on its own: up when the number gets higher, down when it gets lower, like the
    // arrow. Digits that stay the same stand still, a place that is not needed any more rolls out. With another press in between
    // it goes on from what is visible, always in the same short time, so nothing jumps and nothing queues up.
    // The key gets ten pictures per second, so a digit goes straight to the next one instead of through all in between.
    sealed class RollView
    {
        public const double Stagger = .04;
        const int Places = 6;
        Strip<char>[] strips; string target;

        static bool Number(string s, out double v) { v = 0; return s != null && s.Length <= Places && double.TryParse(s.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v); }
        static int Point(string s) { int i = s.IndexOfAny(new[] { ',', '.' }); return i < 0 ? 0 : s.Length - i; }

        public void Set(double now, string before, string after)
        {
            double a, b;
            if (before == after) return;
            if (!Number(before, out a) || !Number(after, out b) || Point(before) != Point(after)) { target = null; return; }     // no reading: simply changes
            if (target != before || strips == null) { strips = new Strip<char>[Places]; string s = before.PadLeft(Places); for (int i = 0; i < Places; i++) strips[i] = new Strip<char>(s[i]); }
            string z = after.PadLeft(Places); int first = Places - Math.Max(before.Length, after.Length);
            for (int i = 0; i < Places; i++) strips[i].Go(now, Stagger * Math.Max(0, i - first), z[i], b > a);
            target = after;
        }

        // One entry per place, the last one is the rightmost. Null = nothing rolls, or the shown text is a different one.
        public Digit[] At(double now, string shown)
        {
            if (target == null || shown != target) return null;
            bool moving = false; foreach (var s in strips) moving |= s.Moving(now);
            if (!moving) return null;
            var d = new Digit[Places];
            for (int i = 0; i < Places; i++) { double p = strips[i].Pos(now); int u = (int)Math.Floor(p); char a = strips[i].Char(u), b = strips[i].Char(u + 1); d[i] = new Digit { Upper = a == 0 ? ' ' : a, Lower = b == 0 ? ' ' : b, Part = p - u }; }
            return d;
        }
    }

    // Right after a switch: once what was not to be seen while choosing, then what stays. Only for a profile with a name.
    //   the clock was there  → the name, then the values
    //   the name was there   → the clock alone, the voltage alone, both fade out and come back together
    //                          without a voltage the clock just turns in and stays
    // A text turns away character by character, each on its own vertical axis, from left to right, and the next one turns in
    // behind it.
    sealed class IntroView
    {
        public const double Spread = .5, Half = .2, FlipSec = Spread + 2 * Half, NameSec = 1.5, PartSec = 1.2, OutSec = .3, InSec = .4;
        enum Kind { Name, Clock, Volt, All }
        Kind[] steps = { Kind.All }; double[] at = { 0 }; Values old; string title; double end = double.NegativeInfinity;

        public void Start(double now, string name, Values before, bool volt)
        {
            if (string.IsNullOrEmpty(name)) return;
            title = name; old = before;
            steps = before.Title != name ? new[] { Kind.Name, Kind.All } : volt ? new[] { Kind.Clock, Kind.Volt, Kind.All } : new[] { Kind.All };
            at = new double[steps.Length]; at[0] = now;
            for (int i = 1; i < at.Length; i++) at[i] = at[i - 1] + FlipSec + (steps[i - 1] == Kind.Name ? NameSec : PartSec);
            end = at[at.Length - 1] + (Fades(at.Length - 1) ? OutSec + InSec : FlipSec);
        }
        public void Cancel() { end = double.NegativeInfinity; }
        public bool Active(double now) { return now < end; }
        int Step(double now) { int i = at.Length - 1; while (i > 0 && now < at[i]) i--; return i; }
        bool Fades(int i) { return i > 0 && steps[i - 1] == Kind.Volt; }
        Values Text(int i, Values v)
        {
            switch (i < 0 ? Kind.All : steps[i])
            {
                case Kind.Name: return new Values { Title = title };
                case Kind.Clock: return new Values { Clock = v.Clock, Unit = v.Unit, Large = true };
                case Kind.Volt: return new Values { Clock = v.Volt, Unit = "V", Large = true };
                default: return v;
            }
        }

        // What is there now, what it takes the place of, how far the flip has come (1 = done), and how visible all of it is.
        public Values Shown(double now, Values values) { if (!Active(now)) return values; int i = Step(now); return Text(Fades(i) && now < at[i] + OutSec ? i - 1 : i, values); }
        public Values Before(double now, Values values) { int i = Step(now); return i == 0 ? old : Text(i - 1, values); }
        public double Flip(double now) { int i = Step(now); return !Active(now) || Fades(i) ? 1 : Math.Max(0, Math.Min(1, (now - at[i]) / FlipSec)); }
        public double Alpha(double now)
        {
            int i = Step(now); if (!Active(now) || !Fades(i)) return 1;
            double t = now - at[i]; return t < OutSec ? 1 - t / OutSec : Math.Min(1, (t - OutSec) / InSec);
        }
        // Pressed in between: the text that can be read best, the selection goes on from it.
        public Values Standing(double now, Values values) { return Flip(now) < .5 ? Before(now, values) : Shown(now, values); }

        // Width of a character with its middle at x (0 … 1 across the key): the old one closes, then the new one opens.
        public static double Width(double flip, double x, bool isNew)
        {
            double t = (flip * FlipSec - x * Spread - (isNew ? Half : 0)) / Half; t = Math.Max(0, Math.Min(1, t));
            return isNew ? Math.Sin(t * Math.PI / 2) : 1 - Math.Sin(t * Math.PI / 2);
        }
    }

    // What stands inside the ring: the jet, or while a profile is selected an arrow. It compares the highest saved clock with
    // that of the profile shown right before the press, 1 = higher, -1 = lower, 0 = the same or not known: the jet stays.
    // Every press pushes the old picture out in the direction of the arrow and the new one in. The jet comes back the same way.
    sealed class MarkView
    {
        public const double SlideSec = .35;
        public int Arrow { get; private set; }
        public int OldArrow { get; private set; }
        public bool OldBoost { get; private set; }
        public int Direction { get; private set; }
        bool boost, known; int slot; double t0 = double.NegativeInfinity;

        public static int Compare(CardState before, CardState after)
        {
            double a = Math.Round(before.MHz), b = Math.Round(after.MHz);     // no reading is NaN: neither higher nor lower
            return b > a ? 1 : b < a ? -1 : 0;
        }

        public void Set(double now, int arrow, int shownSlot, bool isBoost, bool atOnce)
        {
            if (atOnce || !known) t0 = double.NegativeInfinity;
            else if ((arrow != 0 || Arrow != 0) && (arrow != Arrow || shownSlot != slot)) { OldArrow = Arrow; OldBoost = boost; Direction = arrow != 0 ? arrow : Arrow; t0 = now; }
            Arrow = arrow; slot = shownSlot; boost = isBoost; known = true;
        }

        // How far the new picture has come, 1 = in its place. The first picture after a press already shows a part of it.
        public double Slide(double now) { double x = (now - t0 + .05) / (SlideSec + .05); return x >= 1 ? 1 : 1 - Math.Pow(1 - Math.Max(0, x), 3); }
        public bool Moving(double now) { return now < t0 + SlideSec; }
    }
}
