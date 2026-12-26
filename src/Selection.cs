using System;
using System.Globalization;

namespace GpuProfileSwitch
{
    // One key: a press only selects, the profile is switched once the ring is full. No drawing, no clock of its own, so the
    // tests can run it with a made-up time (seconds). There are two rings: the one of the active profile, full at rest, and the
    // white one that fills. Neither ever jumps.
    //   press         → next saved profile; the full ring fades out, the white one fills from the top, slowly at first
    //   press again   → the white ring runs back for a while, stands still or goes on slowly, see Flow, then fills up: it is
    //                   always full exactly one filling time after the last press. How it moves: RingMotion
    //   back at start → nothing left to switch: the white ring stops at once, fades out where it is, then the full one fades in
    //   ring full     → exactly one switch, then wait until the card really shows the profile
    //   the profile changes from outside, the key disappears, the PC is locked, something blocks → selection gone
    sealed class Selection
    {
        public const double OutSec = .26, InSec = .3, StopSec = .5, HintSec = 2.5, ConfirmSec = 8;
        public double FillSec = 3;
        // What the white ring does while one goes on pressing, in percent: -100 = runs back as fast as it fills, 0 = stands still,
        // 100 = goes on at an even speed. The page of the key (settings.html) has the same standard.
        public const int StandardFlow = -75;
        public double Flow = StandardFlow;
        // slower: from versions before 26.12.27.2, how much slower it runs back, 0 … 100, 100 = not at all.
        public static double FlowFrom(string flow, string slower)
        {
            double v;
            if (double.TryParse(flow, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v >= -100 && v <= 100) return v;
            return double.TryParse(slower, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v >= 0 && v <= 100 ? v - 100 : StandardFlow;
        }
        enum Phase { Idle, Fill, Back, Wait }
        Phase phase;
        double t0, fill;            // start of the phase (the last press) and the filling time it began with
        readonly RingMotion ring = new RingMotion();
        Fade rest = new Fade(1), load = new Fade(0);
        int start;                  // the profile that was active when the selection began
        string oldError = "";       // a message that was already there when the switch was sent
        string hint = ""; double hintUntil;

        // An opacity on its way from one value to another.
        struct Fade
        {
            double a, b, t, sec;
            public Fade(double v) { a = b = v; t = 0; sec = 0; }
            public Fade To(double v, double now, double seconds, double wait = 0) { return new Fade { a = At(now), b = v, t = now + wait, sec = seconds }; }
            public double At(double now) { return now >= t + sec ? b : now <= t ? a : a + (b - a) * (now - t) / sec; }
            public bool Moving(double now) { return a != b && now < t + sec; }
        }

        public int Pick { get; private set; }               // 0 = nothing selected
        public int Applied { get; private set; }            // how many switches the card has confirmed
        public bool Waiting { get { return phase == Phase.Wait; } }

        public void Press(double now, CardState s)
        {
            if (phase == Phase.Wait) return;                // the switch is on its way
            hint = "";
            if (s.Blocked != "") { Cancel(now); Hint(s.Blocked, now); return; }
            if (s.Active < 0 || s.Used == 0) return;
            int slot = Pick != 0 ? Pick : s.Active;
            for (int i = 0; i < 5; i++) { slot = slot % 5 + 1; if (s.IsUsed(slot)) break; }
            if (Pick == 0) start = s.Active;
            bool had = Pick != 0; double f = Ring(now);
            Pick = slot == s.Active || !s.IsUsed(slot) ? 0 : slot;
            if (!had && Pick == 0) return;
            if (phase == Phase.Idle && f >= 1) f = 0;       // what is left of a switch that did not work
            load = f > 0 ? load.To(1, now, .1) : new Fade(1);
            rest = rest.To(0, now, OutSec);
            if (f == 0) ring.Stand(0);
            t0 = now; fill = FillSec; phase = Pick != 0 ? Phase.Fill : Phase.Back;
            if (Pick != 0) ring.Go(now, fill, Flow, !had);
            else { ring.Stand(f); load = f > 0 ? load.To(0, now, StopSec) : new Fade(0); }      // back at the active profile
        }

        // Returns the profile to switch to, 0 = nothing to do. Fires once per full ring.
        public int Step(double now, CardState s, string notApplied)
        {
            if (hint != "" && now >= hintUntil) hint = "";
            if (phase == Phase.Back && now >= t0 + StopSec) { phase = Phase.Idle; ring.Stand(0); load = new Fade(0); rest = rest.To(1, now, InSec); }
            if (Pick == 0) return 0;
            if (phase == Phase.Wait)
            {
                if (s.Active == Pick) { Applied++; Pick = 0; phase = Phase.Idle; ring.Stand(0); load = new Fade(0); rest = new Fade(1); }
                else if (s.Active > 0 && s.Active != start) Cancel(now);                       // somebody else switched meanwhile
                else if (s.Blocked != "" && s.Active >= 0 && now - t0 >= 1) { Cancel(now); Hint(s.Blocked, now); }   // refused in the last moment
                else if (s.Error != "" && (s.Error != oldError || now - t0 >= 1)) { Cancel(now); Hint(s.Error, now); }
                else if (now - t0 >= ConfirmSec) { Cancel(now); Hint(notApplied, now); }
                return 0;
            }
            if (s.Blocked != "") { Cancel(now); Hint(s.Blocked, now); return 0; }
            if (s.Active != start) { Cancel(now); return 0; }
            if (phase == Phase.Fill && now - t0 >= fill) { phase = Phase.Wait; t0 = now; oldError = s.Error; return Pick; }
            return 0;
        }

        public void Failed(string why, double now) { Cancel(now); Hint(why, now); }
        void Hint(string text, double now) { hint = text; hintUntil = now + HintSec; }
        void Cancel(double now)
        {
            if (Pick == 0) return;
            ring.Stand(Ring(now)); Pick = 0; phase = Phase.Idle;
            load = load.To(0, now, OutSec); rest = rest.To(1, now, InSec, OutSec);
        }

        public string HintText { get { return hint; } }

        // How full the white ring is, 0 … 1, and how visible it and the full ring of the active profile are.
        public double Ring(double now) { return phase == Phase.Wait ? 1 : phase == Phase.Idle && load.At(now) <= 0 ? 0 : ring.At(now); }        // faded out = empty
        public double RingSpeed(double now) { return phase == Phase.Wait ? 0 : ring.Speed(now); }      // filling = positive, in rings per second
        public double LoadAlpha(double now) { return load.At(now); }
        public double RestAlpha(double now) { return rest.At(now); }
        public bool Preview { get { return phase != Phase.Idle; } }     // from the first press until the switch is confirmed or the ring has faded out
        public bool Moving(double now) { return phase != Phase.Idle || load.Moving(now) || rest.Moving(now); }
        // Seconds until the hint goes away, for the sleeping time of the drawing loop.
        public double HintLeft(double now) { return hint == "" ? double.MaxValue : Math.Max(0, hintUntil - now); }
    }
}
