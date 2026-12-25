using System;

namespace GpuProfileSwitch
{
    // What stands below the jet: clock and voltage, or the clock alone and large.
    struct Values
    {
        public string Clock, Unit, Volt; public bool Large;
    }

    // The way from the saved values of a selected profile to the measured ones and back: the old text is wiped away from left
    // to right, then the new one appears the same way. Everything else (a new reading, the next profile) simply changes.
    // No drawing and no clock of its own, like Selection.
    sealed class ValueView
    {
        public const double WipeSec = .3;       // each way; three pictures
        Values old, cur; bool preview, known; double t0 = double.NegativeInfinity, end = 1;

        public void Set(double now, Values v, bool isPreview, bool atOnce)
        {
            if (atOnce || !known) t0 = double.NegativeInfinity;
            else if (isPreview != preview && !Leaving(now)) { end = To(now); old = cur; t0 = now; }
            cur = v; preview = isPreview; known = true;
        }

        bool Leaving(double now) { return now < t0 + WipeSec; }
        public Values Shown(double now) { return Leaving(now) ? old : cur; }
        // The visible part, 0 = left end, 1 = right end.
        public double From(double now) { return Leaving(now) ? (now - t0) / WipeSec : 0; }
        public double To(double now) { return Leaving(now) ? end : Moving(now) ? (now - t0) / WipeSec - 1 : 1; }
        public bool Moving(double now) { return now < t0 + 2 * WipeSec; }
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
