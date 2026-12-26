using System;
using System.Collections.Generic;

namespace GpuProfileSwitch
{
    // How the white ring moves: like something with a weight, so neither its place nor its speed ever jumps.
    //   first press           → starts slowly, gets faster, full exactly at the end of the filling time
    //   press while it fills  → brakes, turns round and runs back at an even speed
    //   more quick presses    → it simply runs on, a press only makes the way back longer
    //   a short stop          → brakes, turns round, starts slowly again
    // The slower the way back, the more of this is just waiting: from a flow of -50 on that gets shorter and the rest fills calmly
    // instead. At 0 nothing runs back at all, the ring brakes, waits a moment and goes on from there. Above 0 it does not even
    // stop: it only gets slower and goes on, at 100 so evenly that it needs exactly the new filling time for the rest.
    // Every press makes a new plan out of the place and the speed at that moment: a few pieces of constant acceleration.
    // No clock of its own, like Selection.
    sealed class RingMotion
    {
        const double BrakeSec = .4,         // from filling to running back
                     LandSec = .3,          // from running back to standing still
                     BackSec = 1,           // at least this long on the way back, so quick presses never meet a change of speed
                     Ramp = .4,             // part of the way to full in which it gets faster
                     Top = .999;            // full only when the profile is switched
        struct Piece { public double T, X, V, A; }
        readonly List<Piece> plan = new List<Piece>();
        double t, x, v;                     // the end of the plan

        public void Stand(double place) { plan.Clear(); t = double.NegativeInfinity; x = place; v = 0; }

        public double At(double now) { Piece p; if (!Find(now, out p)) return x; double s = now - p.T; return Math.Max(0, Math.Min(1, p.X + p.V * s + p.A * s * s / 2)); }
        public double Speed(double now) { Piece p; return Find(now, out p) ? p.V + p.A * (now - p.T) : v; }
        bool Find(double now, out Piece p)
        {
            p = new Piece(); if (plan.Count == 0 || now >= t) return false;
            for (int i = plan.Count - 1; i >= 0; i--) { p = plan[i]; if (now >= p.T) break; }
            return true;
        }
        void Add(double sec, double a) { if (sec <= 0) return; plan.Add(new Piece { T = t, X = x, V = v, A = a }); t += sec; x += v * sec + a * sec * sec / 2; v += a * sec; }

        // flow = percent, see Selection. first = nothing was selected before.
        public void Go(double now, double fillSec, double flow, bool first)
        {
            double place = At(now), speed = Speed(now), end = now + fillSec, turn = now;
            plan.Clear(); t = now; x = place; v = speed;
            if (!first || x > 0)
            {
                double back = Math.Max(0, -flow / 100), calm = Math.Max(0, 1 - 2 * back), u = back / fillSec, a = (1 / (1 - Ramp / 2) / fillSec + u) / Math.Min(BrakeSec, .15 * fillSec), d = Math.Max(back, .25) / fillSec / Math.Min(LandSec, .1 * fillSec);
                if (v < 0 && x > 1e-9) d = Math.Max(d, v * v / 2 / x);         // never past empty, also if it was faster before
                // Around where the way back and the new time meet, as if both ran evenly.
                double wait = Math.Min(BackSec, .3 * fillSec);
                turn = now + Math.Max(wait, place * fillSec / (1 + back) * (1 - calm) + wait * calm);
                if (x >= Top && calm < 1) v = Math.Min(0, v);
                double go = Math.Max(0, flow / 100) * (1 - place) / fillSec;       // how fast it goes on, 0 = brakes to a stop first
                if (v > go) { double b = Math.Max(a, v * v / 2 / ((Top - x) * (1 - calm) + (1 - x) / 2 * calm)); Add((v - go) / b, -b); v = go; }
                if (flow > 0)
                {
                    if (v < 0) { Add(-v / d, d); v = 0; }
                    Add((go - v) / a, a); v = go;
                }
                else
                {
                    // The even speed, less if there is no room for it before the ring is empty.
                    double even = Math.Min(u, Math.Sqrt(2 * (x + v * v / 2 / a) / (1 / a + 1 / d)));
                    if (v > -even) Add((even + v) / a, -a); else Add((-v - even) / d, d);
                    v = -even;
                    double room = even > 0 ? Math.Max(0, x - even * even / 2 / d) / even : 0;
                    Add(Math.Min(room, Math.Max(0, turn - t - even / d)), 0);
                    Add(even / d, d); v = 0; if (x < 1e-6) x = 0;
                }
            }
            Add(turn - t, 0);                           // stands there until then, so quick presses do not make it twitch
            double left = end - t, w = ((1 - x) / left - v * Ramp / 2) / (1 - Ramp / 2);
            Add(left * Ramp, (w - v) / (left * Ramp)); Add(left * (1 - Ramp), 0); t = end; x = 1;
        }
    }
}
