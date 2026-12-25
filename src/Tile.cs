using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace GpuProfileSwitch
{
    enum TileMode { Normal, Hint, Off }     // Hint = two lines of text instead of the readings, Off = nothing readable

    // Everything one picture depends on. Same signature = nothing to send.
    sealed class TileData
    {
        public TileMode Mode;
        public int Pick, Active;            // shown number and the profile on the card, 0 = "P–"
        public bool Boost, RingBoost;       // the shown number is the boost profile, also while it is only selected; it is on the card
        public int Arrow, OldArrow, Direction; public bool OldBoost; public double Slide = 1;   // 0 = jet, 1 = up, -1 = down, and the way in; see MarkView
        public double Progress, LoadAlpha = 1, RestAlpha = 1;   // the white ring that fills, and the full one of the active profile
        public Values V; public double From, To = 1;            // clock and voltage, and the visible part of them while they are wiped
        public Digit[] RollClock, RollVolt;                     // rolling digits instead of the text, null = at rest; see RollView
        static string Roll(Digit[] d) { return d == null ? "" : string.Concat(d.Select(x => "" + x.Upper + x.Lower + (int)Math.Round(x.Part * 60) + ";")); }
        public Shift Shift;                                     // V pushes out another text, null = at rest
        public Values Old; public double Flip = 1;              // the text that turns away while V turns in; see IntroView
        public double Alpha = 1;                                // how visible the text is
        public string Hint = "";
        public string Signature { get { return Mode + "|" + Pick + "|" + Active + "|" + Boost + RingBoost + "|" + Arrow + (Slide < 1 ? "/" + OldArrow + OldBoost + Direction + (int)Math.Round(Slide * 60) : "") + "|" + (LoadAlpha > 0 ? (int)Math.Round(Progress * 240) : 0) + "|" + (int)Math.Round(LoadAlpha * 20) + "|" + (int)Math.Round(RestAlpha * 20) + "|" + (int)Math.Round(Alpha * 20) + "|" + (Flip < 1 ? (int)Math.Round(Flip * 90) + "/" + Old.Clock + Old.Volt + Old.Title + "/" : "") + V.Title + V.Clock + V.Unit + "|" + (V.Large ? "large" : V.Volt) + "|" + (int)Math.Round(From * 60) + "|" + (int)Math.Round(To * 60) + "|" + Roll(RollClock) + "|" + Roll(RollVolt) + "|" + (Shift == null ? "" : Shift.Upper.Title + Shift.Upper.Clock + "/" + Shift.Lower.Title + Shift.Lower.Clock + (int)Math.Round(Shift.Part * 60) + Roll(Shift.UpperRoll) + Roll(Shift.LowerRoll)) + "|" + Hint; } }
    }

    static class Tile
    {
        const int S = 144;
        static readonly Color Purple = Color.FromArgb(192, 139, 255), Yellow = Color.FromArgb(255, 217, 59), Orange = Color.FromArgb(255, 147, 32), Grey = Color.FromArgb(120, 118, 130), Red = Color.FromArgb(255, 59, 48), Green = Color.FromArgb(48, 209, 88), RedGrey = Color.FromArgb(186, 116, 112);
        static readonly string Face = FontFamily.Families.Any(f => f.Name == "Bahnschrift") ? "Bahnschrift" : "Segoe UI";

        // The jet as vector paths, size about 500 x 500.
        const string Jet = "M516 15C500 75 480 105 434 147L428 152 428 182 389 240 405 405 376 435 280 366 275 373 265 392 266 446 248 463 197 427 205 385 222 376 214 368 205 380 183 368 153 341 150 326 105 338 67 285 85 267 138 267 157 257 165 252 145 228 92 158 123 128 292 142 348 102 378 104 384 104C425 55 460 32 516 15Z";
        const string Cuts = "M251 195 292 142M270 248 384 104M283 262 428 152M338 278 389 238M130 282 157 257 228 241 154 310ZM289 303 222 376 252 400 275 373ZM166 314 215 365";
        const string Fire1 = "M146 349C110 355 80 385 54 434L76 425C50 455 30 490 12 518 50 500 85 482 109 460L100 484C155 455 185 420 186 387Z";
        const string Fire2 = "M153 356C118 365 92 402 88 428 78 445 70 458 63 471 105 456 168 425 181 385Z";
        const string Fire3 = "M158 361C132 372 112 400 106 429 140 420 170 405 177 384Z";

        // Absolute M, L, C and Z, as many points as follow.
        static GraphicsPath Shape(string d)
        {
            var p = new GraphicsPath(FillMode.Winding); var at = PointF.Empty; char cmd = 'M'; var n = new List<float>();
            foreach (Match m in Regex.Matches(d, @"[MLCZ]|-?\d+(\.\d+)?"))
            {
                char c = m.Value[0];
                if (c == 'Z') { p.CloseFigure(); continue; }
                if (char.IsLetter(c)) { cmd = c; n.Clear(); continue; }
                n.Add(float.Parse(m.Value, CultureInfo.InvariantCulture));
                if (n.Count < (cmd == 'C' ? 6 : 2)) continue;
                var to = new PointF(n[n.Count - 2], n[n.Count - 1]);
                if (cmd == 'M') { p.StartFigure(); cmd = 'L'; }
                else if (cmd == 'L') p.AddLine(at, to);
                else p.AddBezier(at, new PointF(n[0], n[1]), new PointF(n[2], n[3]), to);
                at = to; n.Clear();
            }
            return p;
        }

        static Graphics New(Bitmap b)
        {
            var g = Graphics.FromImage(b);
            g.SmoothingMode = SmoothingMode.AntiAlias; g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            return g;
        }

        static void Fill(Graphics g, string d, Color c) { using (var p = Shape(d)) using (var b = new SolidBrush(c)) g.FillPath(b, p); }

        // Centre of the jet at the given point.
        static void DrawJet(Graphics g, float x, float y, float scale, Color c, bool fire, bool big)
        {
            var old = g.Save();
            g.TranslateTransform(x, y); g.ScaleTransform(scale, scale); g.TranslateTransform(-275, -255);
            using (var p = Shape(Jet)) using (var pen = new Pen(Color.Black, 44) { LineJoin = LineJoin.Round }) g.DrawPath(pen, p);
            if (fire)
            {
                var o = g.Save();
                float k = big ? 1.22f : 1; g.TranslateTransform(166, 367); g.ScaleTransform(k, k); g.TranslateTransform(-166, -367);
                Fill(g, Fire1, Color.FromArgb(255, 59, 31)); Fill(g, Fire2, Color.FromArgb(255, 154, 26)); Fill(g, Fire3, Color.FromArgb(255, 225, 74));
                g.Restore(o);
            }
            Fill(g, Jet, c);
            using (var p = Shape(Cuts)) using (var pen = new Pen(Color.Black, 11) { LineJoin = LineJoin.Round }) g.DrawPath(pen, p);
            g.Restore(old);
        }

        // The arrow for a higher or lower clock, thick and wide, in the middle of the ring.
        static void DrawArrow(Graphics g, float y, int arrow)
        {
            var old = g.Save(); Color c = arrow > 0 ? Green : Red;
            g.TranslateTransform(48, 47 + y); g.ScaleTransform(1, arrow > 0 ? 1 : -1);
            using (var p = Shape("M0 -28 27 0 12 0 12 25 -12 25 -12 0 -27 0Z")) using (var b = new SolidBrush(c)) using (var pen = new Pen(c, 4) { LineJoin = LineJoin.Round }) { g.FillPath(b, p); g.DrawPath(pen, p); }
            g.Restore(old);
        }

        static void DrawMark(Graphics g, float y, int arrow, Color jet, bool fire, bool boost)
        {
            if (arrow != 0) DrawArrow(g, y, arrow); else DrawJet(g, boost ? 49 : 48.5f, (boost ? 46 : 46.5f) + y, .112f, jet, fire, boost);
        }

        static readonly RectangleF Round = new RectangleF(48 - 39, 47 - 39, 78, 78);
        static void Track(Graphics g) { using (var pen = new Pen(Color.FromArgb(41, 255, 255, 255), 4.5f)) g.DrawEllipse(pen, Round); }
        static void Ring(Graphics g, double progress, double alpha, Color c)
        {
            int a = (int)(255 * Math.Max(0, Math.Min(1, alpha)));
            if (a == 0 || progress <= 0) return;
            progress = Math.Max(progress, .001);            // GDI+ throws "out of memory" for an arc that is almost a point
            using (var pen = new Pen(Color.FromArgb(a, c), 4.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                if (progress >= 1) g.DrawEllipse(pen, Round); else g.DrawArc(pen, Round, -90, (float)(360 * progress));
        }

        // Number and unit on one baseline, centred, smaller until it fits.
        static void Line(Graphics g, string text, string unit, float middle, float baseline, float px, float unitPx, float room, Color c, Color c2, float left = float.NaN)
        {
            using (var ff = new FontFamily(Face))
                for (; ; px -= 1, unitPx -= .5f)
                    using (var p = new GraphicsPath(FillMode.Winding))   // the outlines of some letters overlap
                    {
                        Add(p, ff, text, 0, px);
                        if (unit != "") Add(p, ff, unit, p.GetBounds().Right + 3, unitPx);
                        var b = p.GetBounds();
                        if (b.Width > room && px > 10) continue;
                        if (b.Width < 1) return;
                        using (var m = new Matrix()) { m.Translate((float.IsNaN(left) ? middle - b.Width / 2 : left) - b.X, baseline); p.Transform(m); }
                        b = p.GetBounds();
                        using (var br = new LinearGradientBrush(new RectangleF(b.X - 1, b.Y - 1, b.Width + 2, b.Height + 2), c, c2, LinearGradientMode.Horizontal)) g.FillPath(br, p);
                        return;
                    }
        }

        // Clock and voltage, the clock alone and large, or the name of the profile. turn: how wide a character with its middle at
        // x is right now, 0 … 1; null = everything is at rest.
        static void Readings(Graphics g, Values v, Func<float, double> turn, Digit[] clock = null, Digit[] volt = null)
        {
            if (v.Title != null) { Title(g, v.Title, turn); return; }
            bool alone = v.Unit == "V";                      // the voltage alone, in its colours
            Color cc = v.Clock == null ? Grey : alone ? Yellow : Purple;
            if (v.Large) Column(g, v.Clock ?? "–", v.Clock == null ? "" : v.Unit, 131, 44, 20, cc, v.Clock != null && alone ? Orange : cc, turn, clock);
            else
            {
                Column(g, v.Clock ?? "–", v.Clock == null ? "" : v.Unit, 113, 27, 16, cc, cc, turn, clock);
                Column(g, v.Volt ?? "–", v.Volt == null ? "" : "V", 137, 27, 16, v.Volt == null ? Grey : Yellow, v.Volt == null ? Grey : Orange, turn, volt);
            }
        }

        // Two texts on their way up or down below the ring, soft at both edges while they move.
        static void Shifted(Graphics g, Shift s)
        {
            const float Y = 90, H = S - Y;
            var old = g.Save(); g.SetClip(new RectangleF(0, Y, S, H), CombineMode.Intersect);
            for (int n = 0; n < 2; n++)
            {
                double off = n - s.Part; if (Math.Abs(off) >= .98) continue;
                var o = g.Save(); g.TranslateTransform(0, (float)off * H); Readings(g, n == 0 ? s.Upper : s.Lower, null, n == 0 ? s.UpperRoll : s.LowerRoll); g.Restore(o);
            }
            int a = (int)(255 * Math.Sin(Math.PI * Math.Max(0, Math.Min(1, s.Part)))); const float E = 12;
            if (a > 0) foreach (bool top in new[] { true, false })
            {
                var r = new RectangleF(0, top ? Y : S - E, S, E); Color dark = Color.FromArgb(a, 0, 0, 0);
                using (var br = new LinearGradientBrush(new RectangleF(0, r.Y - 1, S, E + 2), top ? dark : Color.Transparent, top ? Color.Transparent : dark, LinearGradientMode.Vertical)) g.FillRectangle(br, r);
            }
            g.Restore(old);
        }

        // Where each character of a text begins at 1 px, and where the last one ends.
        static float[] Steps(Graphics g, FontFamily ff, string[] chars)
        {
            var x = new float[chars.Length + 1]; string s = "";
            using (var f = new Font(ff, 100, FontStyle.Bold, GraphicsUnit.Pixel)) using (var fmt = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap | StringFormatFlags.NoClip })
                for (int i = 0; i < chars.Length; i++) { s += chars[i]; x[i + 1] = g.MeasureString(s, f, PointF.Empty, fmt).Width / 100; }
            return x;
        }

        static string[] Chars(string s) { var l = new List<string>(); var e = StringInfo.GetTextElementEnumerator(s); while (e.MoveNext()) l.Add((string)e.Current); return l.ToArray(); }

        // Turned around its own vertical middle. False = nothing to draw: seen from the side, or a space.
        static bool Turn(GraphicsPath p, Func<float, double> turn)
        {
            if (p.PointCount == 0) return false;        // a space
            if (turn == null) return true;
            var b = p.GetBounds(); if (b.Width <= 0) return false;
            float mid = b.X + b.Width / 2, w = (float)turn(mid);
            if (w < .04f) return false;
            using (var m = new Matrix()) { m.Translate(mid, 0); m.Scale(w, 1); m.Translate(-mid, 0); p.Transform(m); }
            return true;
        }

        // The name, white, in the middle of the space below the ring, smaller until it fits.
        static void Title(Graphics g, string text, Func<float, double> turn)
        {
            var chars = Chars(text);
            using (var ff = new FontFamily(Face)) using (var all = new GraphicsPath(FillMode.Winding))
            {
                var at = Steps(g, ff, chars); float px = Math.Min(38, 134 / Math.Max(.1f, at[chars.Length])), left = (S - at[chars.Length] * px) / 2;
                for (int i = 0; i < chars.Length; i++)
                    using (var p = new GraphicsPath(FillMode.Winding))
                    {
                        Add(p, ff, chars[i], left + at[i] * px, px);
                        using (var m = new Matrix()) { m.Translate(0, 115 + .36f * px); p.Transform(m); }
                        if (Turn(p, turn)) all.AddPath(p, false);
                    }
                using (var b = new SolidBrush(Color.White)) g.FillPath(b, all);
            }
        }

        // Clock and voltage stand on one vertical line below the left edge of the "P": digits end there, units begin there.
        // Every digit gets the same room, so nothing moves when a reading changes.
        const float PLeft = -20.5f, Edge = 113 + PLeft;
        static void Column(Graphics g, string text, string unit, float baseline, float px, float unitPx, Color c, Color c2, Func<float, double> turn, Digit[] roll)
        {
            using (var ff = new FontFamily(Face)) using (var all = new GraphicsPath(FillMode.Winding))
            {
                float cell = 0;
                for (char d = '0'; d <= '9'; d++) using (var p = new GraphicsPath()) { Add(p, ff, d.ToString(), 0, 100); cell = Math.Max(cell, p.GetBounds().Width); }
                cell = (cell + 7) * px / 100;
                float fit = Math.Min(1, (Edge - 5) / (4 * cell + (text.IndexOf(',') + text.IndexOf('.') > -2 ? px * .3f : 0)));    // room for four digits, always the same size
                px *= fit; cell *= fit;
                float x = Edge - 2;
                if (roll != null) Rolling(g, ff, roll, x, cell, baseline, px, c, c2);
                else for (int i = text.Length - 1; i >= 0; i--)
                    using (var p = new GraphicsPath(FillMode.Winding))
                    {
                        Add(p, ff, text[i].ToString(), 0, px);
                        var b = p.GetBounds(); float w = text[i] == ',' || text[i] == '.' ? b.Width + .07f * px : cell;
                        using (var m = new Matrix()) { m.Translate(x - w + (w - b.Width) / 2 - b.X, baseline); p.Transform(m); }
                        if (Turn(p, turn)) all.AddPath(p, false);
                        x -= w;
                    }
                var parts = unit == "" ? new string[0] : turn == null ? new[] { unit } : Chars(unit); var at = Steps(g, ff, parts); float shift = float.NaN;
                for (int i = 0; i < parts.Length; i++)
                    using (var p = new GraphicsPath(FillMode.Winding))
                    {
                        Add(p, ff, parts[i], at[i] * unitPx, unitPx);
                        if (i == 0) shift = Edge + 3 - p.GetBounds().X;
                        using (var m = new Matrix()) { m.Translate(shift, baseline); p.Transform(m); }
                        if (Turn(p, turn)) all.AddPath(p, false);
                    }
                if (all.PointCount == 0) return;
                using (var br = Shade(c, c2, 255)) g.FillPath(br, all);
            }
        }
        static LinearGradientBrush Shade(Color c, Color c2, int alpha) { return new LinearGradientBrush(new RectangleF(20, 80, 110, 64), Color.FromArgb(alpha, c), Color.FromArgb(alpha, c2), LinearGradientMode.Horizontal) { WrapMode = WrapMode.TileFlipX }; }

        // The digits of Column on their way: each one moves up or down in a window as high as its line and fades towards the edges.
        static void Rolling(Graphics g, FontFamily ff, Digit[] roll, float x, float cell, float baseline, float px, Color c, Color c2)
        {
            var old = g.Save(); g.SetClip(new RectangleF(0, baseline - .78f * px, S, .86f * px), CombineMode.Intersect);
            for (int i = roll.Length - 1; i >= 0; i--)
            {
                float w = cell;
                for (int n = 0; n < 2; n++)
                {
                    char ch = n == 0 ? roll[i].Upper : roll[i].Lower; double off = n - roll[i].Part;
                    if (ch == ' ' || Math.Abs(off) >= .98) continue;
                    using (var p = new GraphicsPath(FillMode.Winding))
                    {
                        Add(p, ff, ch.ToString(), 0, px);
                        var b = p.GetBounds(); if (ch == ',' || ch == '.') w = b.Width + .07f * px;
                        using (var m = new Matrix()) { m.Translate(x - w + (w - b.Width) / 2 - b.X, baseline + (float)off * .86f * px); p.Transform(m); }
                        using (var br = Shade(c, c2, (int)(255 * (1 - off * off)))) g.FillPath(br, p);
                    }
                }
                x -= w;
            }
            g.Restore(old);
        }

        // Black over the part that is not visible, with a soft edge.
        static void Wipe(Graphics g, double from, double to)
        {
            const float X0 = 2, X1 = 144, Soft = 40, Y = 90;
            Action<double, bool> cover = (e, leftSide) =>
            {
                float x = (float)(X0 - Soft + (X1 - X0 + Soft) * e);
                if (leftSide) { if (x > 0) g.FillRectangle(Brushes.Black, 0, Y, x + .5f, S - Y); } else if (x + Soft < S) g.FillRectangle(Brushes.Black, x + Soft - .5f, Y, S, S - Y);
                var r = new RectangleF(x, Y, Soft, S - Y);
                using (var br = new LinearGradientBrush(new RectangleF(x - 1, Y, Soft + 2, S - Y), leftSide ? Color.Black : Color.Transparent, leftSide ? Color.Transparent : Color.Black, LinearGradientMode.Horizontal)) g.FillRectangle(br, r);
            };
            if (from > 0) cover(from, true);
            if (to < 1) cover(to, false);
        }

        // Baseline at y = 0.
        static void Add(GraphicsPath p, FontFamily ff, string t, float x, float px)
        {
            p.AddString(t, ff, (int)FontStyle.Bold, px, new PointF(x, -px * ff.GetCellAscent(FontStyle.Bold) / ff.GetEmHeight(FontStyle.Bold)), StringFormat.GenericTypographic);
        }

        public static Bitmap Draw(TileData t)
        {
            var bmp = new Bitmap(S, S, PixelFormat.Format32bppArgb);
            using (var g = New(bmp))
            {
                g.Clear(Color.Black);
                bool off = t.Mode == TileMode.Off;
                Color main = off ? Color.FromArgb(92, 90, 100) : t.Boost ? Red : Color.White;
                Track(g);
                if (!off) { Ring(g, 1, t.RestAlpha, t.RingBoost ? Red : Color.White); Ring(g, t.Progress, t.LoadAlpha, Color.White); }
                if (t.Slide >= 1 || off) DrawMark(g, 0, off ? 0 : t.Arrow, main, !off, t.Boost);
                else
                    using (var inside = new GraphicsPath())     // both pictures move behind the ring
                    {
                        const float Way = 72; float to = -t.Direction * Way;
                        var all = g.Save(); inside.AddEllipse(48 - 36, 47 - 36, 72, 72); g.SetClip(inside);
                        DrawMark(g, (float)(to * t.Slide), t.OldArrow, t.OldBoost ? Red : Color.White, true, t.OldBoost);
                        DrawMark(g, (float)(to * (t.Slide - 1)), t.Arrow, main, true, t.Boost);
                        g.Restore(all);
                    }

                // The number: slanted, with a thin cut through it. Grey as long as the profile is only selected, for the boost profile a
                // reddish grey that turns red once it is on the card.
                bool known = t.Pick >= 1 && t.Pick <= 5;
                var o = g.Save();
                g.TranslateTransform(113, 62);
                using (var m = new Matrix(1, 0, -.158f, 1, 0, 0)) g.MultiplyTransform(m);
                Color pc = off || !known ? Grey : t.Pick != t.Active ? (t.Boost ? RedGrey : Color.FromArgb(153, 153, 153)) : t.Boost ? Red : Color.White;
                Line(g, known ? "P" + t.Pick : "P–", "", 0, 0, 40, 0, 47, pc, pc, PLeft);
                using (var pen = new Pen(Color.Black, 2.4f)) g.DrawLine(pen, -25, -9, 27, -14);
                g.Restore(o);

                if (t.Mode == TileMode.Hint && t.Hint != "")
                {
                    int i = t.Hint.IndexOf(' ');
                    if (i < 0) Line(g, t.Hint, "", 72, 122, 24, 0, 136, Yellow, Orange);
                    else { Line(g, t.Hint.Substring(0, i), "", 72, 112, 24, 0, 136, Yellow, Orange); Line(g, t.Hint.Substring(i + 1), "", 72, 134, 24, 0, 136, Yellow, Orange); }
                }
                else
                {
                    if (t.Flip < 1) { Readings(g, t.Old, x => IntroView.Width(t.Flip, x / S, false)); Readings(g, t.V, x => IntroView.Width(t.Flip, x / S, true)); }
                    else { if (t.Shift != null) Shifted(g, t.Shift); else Readings(g, t.V, null, t.RollClock, t.RollVolt); Wipe(g, t.From, t.To); }
                    if (t.Alpha < 1) using (var veil = new SolidBrush(Color.FromArgb((int)(255 * (1 - t.Alpha)), 0, 0, 0))) g.FillRectangle(veil, 0, 90, S, S - 90);
                }
            }
            return bmp;
        }

        public static string Base64(TileData t)
        {
            using (var b = Draw(t)) using (var ms = new MemoryStream()) { b.Save(ms, ImageFormat.Png); return Convert.ToBase64String(ms.ToArray()); }
        }

        // --preview <folder> [de]: all states on one sheet, 144 and 72 pixels, plus every key as a file of its own.
        public static void Preview(string dir, bool de)
        {
            Directory.CreateDirectory(dir);
            Func<double, string> v = x => new CardState { Volt = x }.VoltText(de);
            var all = new List<KeyValuePair<string, TileData>>();
            Action<string, string, TileData> add = (d, e, t) => all.Add(new KeyValuePair<string, TileData>(de ? d : e, t));
            Func<string, string, double, bool, Values> val = (c, u, x, large) => new Values { Clock = c, Unit = u, Volt = v(x), Large = large };
            add("P3 aktiv", "P3 active", new TileData { Pick = 3, Active = 3, V = val("210", "MHz", .681, false) });
            add("P1 = Boost, aktiv", "P1 = boost, active", new TileData { Pick = 1, Active = 1, Boost = true, RingBoost = true, V = val("1935", "MHz", .875, false) });
            add("P4 gewählt", "P4 selected", new TileData { Arrow = -1, Pick = 4, Active = 3, RestAlpha = 0, Progress = .5, V = val("1350", "MHz", .725, true) });
            add("P1 gewählt", "P1 selected", new TileData { Arrow = 1, Pick = 1, Active = 3, Boost = true, RestAlpha = 0, Progress = .5, V = val("1935", "MHz", .875, true) });
            add("von Boost weg", "leaving boost", new TileData { Arrow = -1, Pick = 2, Active = 1, RingBoost = true, RestAlpha = .5, Progress = .04, V = val("1860", "MHz", .85, true) });
            add("dazu Volt in Vorschau", "with voltage", new TileData { Arrow = -1, Pick = 4, Active = 3, RestAlpha = 0, Progress = .5, V = val("1350", "MHz", .725, false) });
            add("geladen: weg damit", "applied: old one goes", new TileData { Pick = 4, Active = 4, V = val("1350", "MHz", .725, true), From = .5 });
            add("Live-Werte kommen", "measured ones come", new TileData { Pick = 4, Active = 4, V = val("210", "MHz", .681, false), To = .5 });
            add("P5 aktiv, Prozent", "P5 active, percent", new TileData { Pick = 5, Active = 5, V = val("104", "%", .8, false) });
            add("P2 gewählt, Prozent", "P2 selected, percent", new TileData { Arrow = -1, Pick = 2, Active = 1, RestAlpha = 0, Progress = .5, V = val("105", "%", .85, true) });
            add("gesperrt", "blocked", new TileData { Mode = TileMode.Hint, Pick = 4, Active = 4, Hint = de ? "PC gesperrt" : "PC locked" });
            add("nicht übernommen", "not applied", new TileData { Mode = TileMode.Hint, Pick = 3, Active = 3, Hint = de ? "Nicht gewechselt" : "Not switched" });
            add("eigene Werte", "other values", new TileData { V = val("1700", "MHz", double.NaN, false) });
            add("Afterburner aus", "Afterburner off", new TileData { Mode = TileMode.Off });
            using (var sheet = new Bitmap(7 * 186 + 10, 2 * 290 + 10))
            using (var g = New(sheet))
            using (var f = new Font("Segoe UI", 13, GraphicsUnit.Pixel))
            {
                g.Clear(Color.FromArgb(38, 38, 42));
                for (int i = 0; i < all.Count; i++)
                    using (var b = Draw(all[i].Value)) using (var small = new Bitmap(72, 72)) using (var s = New(small))
                    {
                        s.DrawImage(b, 0, 0, 72, 72);
                        b.Save(Path.Combine(dir, "key-" + (i + 1) + "-144.png"), ImageFormat.Png); small.Save(Path.Combine(dir, "key-" + (i + 1) + "-72.png"), ImageFormat.Png);
                        int x = 16 + i % 7 * 186, y = 12 + i / 7 * 290;
                        g.DrawImage(b, x, y, S, S); g.DrawImage(small, x + 36, y + S + 12, 72, 72);
                        g.DrawString(all[i].Key, f, Brushes.White, x, y + S + 92);
                    }
                sheet.Save(Path.Combine(dir, "preview.png"), ImageFormat.Png);
            }
        }

        // --icons <folder>: the pictures for the Stream Deck's own list, all drawn here.
        public static void Icons(string dir)
        {
            Directory.CreateDirectory(dir);
            Action<string, int, bool> make = (n, px, full) =>
            {
                using (var b = new Bitmap(px, px)) using (var g = New(b))
                {
                    if (full) g.Clear(Color.Black);
                    float k = px / 96f; g.ScaleTransform(k, k);
                    if (full) { g.TranslateTransform(0, 1); Track(g); Ring(g, 1, 1, Color.White); DrawJet(g, 48.5f, 46.5f, .112f, Color.White, true, false); }
                    else   // one colour on transparent, only outline and ring, so it stays readable at 20 pixels
                    {
                        using (var pen = new Pen(Color.White, 7)) g.DrawEllipse(pen, 5, 5, 86, 86);
                        g.TranslateTransform(48, 48); g.ScaleTransform(.125f, .125f); g.TranslateTransform(-280, -245); Fill(g, Jet, Color.White);
                    }
                    b.Save(Path.Combine(dir, n + ".png"), ImageFormat.Png);
                }
            };
            make("action", 20, false); make("action@2x", 40, false); make("category", 28, false); make("category@2x", 56, false);
            make("plugin", 256, true); make("plugin@2x", 512, true); make("key", 72, true); make("key@2x", 144, true);
        }
    }
}
