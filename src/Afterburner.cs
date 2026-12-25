using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Text;

namespace GpuProfileSwitch
{
    // The settings that are on the card right now (Afterburner's control memory, SDK\Include\MACMSharedMemory.h).
    sealed class CardSettings
    {
        public uint Flags;
        public string GpuId = "";
        public int PowerLimit, ThermalLimit, CoreBoost, MemBoost, CoreVoltBoost, CoreClock, MemClock, FanSpeed; public bool FanAuto;
        public double[] CurveOffset = new double[0];        // MHz per point, empty = this card has no curve
    }

    // One saved profile. A key that is missing or empty in the file is null and is not compared.
    sealed class SavedProfile
    {
        public int Slot;
        public int? PowerLimit, ThermalLimit, CoreBoost, MemBoost, CoreVoltBoost, CoreClock, MemClock, FanMode, FanSpeed;
        public double[] CurveOffset, CurveVolt, CurveBase;  // MHz, mV, MHz per point
        CardState max;
        // Highest clock of the saved curve and the voltage that belongs to it, no reading when that is not certain.
        public CardState Max { get { return max ?? (max = Afterburner.Highest(this)); } }
        public bool Empty { get { return PowerLimit == null && ThermalLimit == null && CoreBoost == null && MemBoost == null && CoreVoltBoost == null && CoreClock == null && MemClock == null && FanMode == null && CurveOffset == null; } }
    }

    // Reads only. Which profile is active is not stored anywhere in Afterburner, so the settings on the card are compared
    // with the saved profiles. That also sees a change made in Afterburner itself, by a hotkey or by another program.
    static class Afterburner
    {
        const uint FFan = 0x8, FCoreClock = 0x1, FMemClock = 0x4, FCoreVoltBoost = 0x80, FPower = 0x400, FCoreBoost = 0x800, FMemBoost = 0x1000, FThermal = 0x2000, FCurve = 0x20000;
        const int GpuIdOffset = 3500, CurveOffsetPos = 276;
        // MHz, mean difference per curve point. The card may round points to its 15 MHz steps, so "equal" needs some room;
        // the nearest profile wins.
        const double CurveTolerance = 22;

        public static CardSettings ReadCard()
        {
            try
            {
                using (var m = MemoryMappedFile.OpenExisting("MACMSharedMemory", MemoryMappedFileRights.Read))
                using (var a = m.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read))
                {
                    if (a.ReadUInt32(0) != 0x4D41434D) return null;
                    int head = a.ReadInt32(8), n = a.ReadInt32(12), size = a.ReadInt32(16), master = a.ReadInt32(20);
                    if (n < 1 || size < 236) return null;
                    int e = head + (master >= 0 && master < n ? master : 0) * size;
                    var c = new CardSettings { Flags = a.ReadUInt32(e), CoreClock = a.ReadInt32(e + 4), MemClock = a.ReadInt32(e + 36), FanSpeed = a.ReadInt32(e + 52), FanAuto = (a.ReadUInt32(e + 56) & 1) != 0,
                                               CoreVoltBoost = a.ReadInt32(e + 124), PowerLimit = a.ReadInt32(e + 172), CoreBoost = a.ReadInt32(e + 188), MemBoost = a.ReadInt32(e + 204), ThermalLimit = a.ReadInt32(e + 220) };
                    if (size >= GpuIdOffset + 260)
                    {
                        int p = a.ReadInt32(e + CurveOffsetPos + 8);
                        if ((c.Flags & FCurve) != 0 && p > 0 && p <= 256)
                        {
                            c.CurveOffset = new double[p];
                            for (int i = 0; i < p; i++) c.CurveOffset[i] = a.ReadInt32(e + CurveOffsetPos + 12 + i * 12 + 8) / 1000.0;
                        }
                        var b = new byte[260]; a.ReadArray(e + GpuIdOffset, b, 0, 260);
                        int z = Array.IndexOf(b, (byte)0); c.GpuId = Encoding.ASCII.GetString(b, 0, z < 0 ? 260 : z);
                    }
                    return c;
                }
            }
            catch { return null; }
        }

        // Clock and voltage as Afterburner measures them (SDK\Include\MAHMSharedMemory.h). The voltage is there only when
        // voltage monitoring is unlocked in Afterburner's settings.
        public static void ReadSensors(CardState s)
        {
            try
            {
                using (var m = MemoryMappedFile.OpenExisting("MAHMSharedMemory", MemoryMappedFileRights.Read))
                using (var a = m.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read))
                {
                    if (a.ReadUInt32(0) != 0x4D41484D) return;
                    int head = a.ReadInt32(8), n = a.ReadInt32(12), size = a.ReadInt32(16);
                    if (size < 1324 || n > 1024) return;
                    for (int i = 0; i < n; i++)
                    {
                        int e = head + i * size; uint id = a.ReadUInt32(e + 1320);
                        if (id != 0x20 && id != 0x40) continue;
                        if (a.ReadUInt32(e + 1316) != 0) continue;
                        double v = a.ReadSingle(e + 1300);
                        if (v <= 0 || v >= 1e6 || double.IsNaN(v)) continue;
                        if (id == 0x20) s.MHz = v; else s.Volt = v > 10 ? v / 1000 : v;
                    }
                }
            }
            catch { }
        }

        static string folder;
        public static string Folder()
        {
            if (folder != null) return folder;
            foreach (var hive in new[] { Microsoft.Win32.RegistryView.Registry32, Microsoft.Win32.RegistryView.Registry64 })
                try
                {
                    using (var k = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, hive).OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Afterburner"))
                    {
                        string u = k == null ? null : k.GetValue("UninstallString") as string;
                        if (u == null) continue;
                        string d = Path.GetDirectoryName(u.Trim().Trim('"'));
                        if (File.Exists(Path.Combine(d, "MSIAfterburner.exe"))) return folder = d;
                    }
                }
                catch { }
            string std = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "MSI Afterburner");
            return File.Exists(Path.Combine(std, "MSIAfterburner.exe")) ? folder = std : null;
        }

        static string file; static DateTime stamp; static List<SavedProfile> cache = new List<SavedProfile>();
        public static List<SavedProfile> Profiles(string gpuId)
        {
            try
            {
                string d = Folder(); if (d == null) return cache = new List<SavedProfile>();
                string f = Path.Combine(d, "Profiles", gpuId + ".cfg");
                if (gpuId == "" || !File.Exists(f))
                {
                    // Older Afterburner without the id in its memory: only safe when there is exactly one card file.
                    var all = Directory.GetFiles(Path.Combine(d, "Profiles"), "VEN_*.cfg");
                    if (all.Length != 1) return new List<SavedProfile>();
                    f = all[0];
                }
                DateTime t = File.GetLastWriteTimeUtc(f);
                if (f != file || t != stamp) { cache = Parse(File.ReadAllLines(f, Encoding.GetEncoding(1252))); file = f; stamp = t; }
            }
            catch { }
            return cache;
        }

        public static List<SavedProfile> Parse(IEnumerable<string> lines)
        {
            var r = new List<SavedProfile>(); Dictionary<string, string> w = null; int slot = 0;
            Action done = () => { if (w != null) { var p = Make(slot, w); if (!p.Empty) r.Add(p); } w = null; };
            foreach (string raw in lines)
            {
                string z = raw.Trim();
                if (z.StartsWith("["))
                {
                    done();
                    if (z.Length == 10 && z.StartsWith("[Profile") && z[8] >= '1' && z[8] <= '5') { slot = z[8] - '0'; w = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); }
                    continue;
                }
                int k = z.IndexOf('=');
                if (w != null && k > 0) w[z.Substring(0, k)] = z.Substring(k + 1).Trim();
            }
            done();
            r.Sort((a, b) => a.Slot.CompareTo(b.Slot));
            return r;
        }

        static SavedProfile Make(int slot, Dictionary<string, string> w)
        {
            Func<string, int?> i = k => { string t; int v; return w.TryGetValue(k, out t) && int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : (int?)null; };
            var p = new SavedProfile { Slot = slot, PowerLimit = i("PowerLimit"), ThermalLimit = i("ThermalLimit"), CoreBoost = i("CoreClkBoost"), MemBoost = i("MemClkBoost"), CoreVoltBoost = i("CoreVoltageBoost"),
                                       CoreClock = i("CoreClk"), MemClock = i("MemClk"), FanMode = i("FanMode"), FanSpeed = i("FanSpeed") };
            string hex;
            if (w.TryGetValue("VFCurve", out hex) && hex.Length >= 24)
                try
                {
                    // 12 bytes header (number of points at byte 4), then three floats per point: mV, MHz, offset in MHz.
                    var b = new byte[hex.Length / 2];
                    for (int k = 0; k < b.Length; k++) b[k] = byte.Parse(hex.Substring(k * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    int n = BitConverter.ToInt32(b, 4);
                    if (n > 0 && n <= 256 && b.Length >= 12 + n * 12)
                    {
                        p.CurveOffset = new double[n]; p.CurveVolt = new double[n]; p.CurveBase = new double[n];
                        for (int k = 0; k < n; k++) { p.CurveVolt[k] = BitConverter.ToSingle(b, 12 + k * 12); p.CurveBase[k] = BitConverter.ToSingle(b, 16 + k * 12); p.CurveOffset[k] = BitConverter.ToSingle(b, 20 + k * 12); }
                    }
                }
                catch { }
            return p;
        }

        // Afterburner can save the card's base curve with a bump: it climbs far too steeply for a few points and then falls
        // back. Taken literally that would be a clock the card never runs at. A bump that ends in such a fall is replaced by a
        // straight line. If the highest point still lies behind a jump, there is more than one fall, or the curve has no upper
        // limit within the usual voltages, the curve is not trusted and there is no number.
        public static CardState Highest(SavedProfile p)
        {
            const double Step = 35, Grid = 15;      // MHz: a real curve rises by less per point; the card knows multiples of 15 only
            var none = new CardState(); double[] v = p.CurveVolt, o = p.CurveOffset;
            if (v == null || p.CurveBase == null || o == null) return none;
            var b = (double[])p.CurveBase.Clone(); int n = b.Length, falls = 0, from = -1, to = -1;
            for (int i = 1; i < n; i++)
            {
                if (!(v[i] > v[i - 1])) return none;
                if (b[i] >= b[i - 1] - .5) continue;
                if (++falls > 1) return none;
                to = i; from = i - 1;
                while (from > 0 && b[from] - b[from - 1] > Step) from--;
            }
            if (falls == 1)
            {
                if (from < 1 || b[to] < b[from - 1] || b[to] - b[from - 1] > Step * (to - from + 1)) return none;
                for (int i = from; i < to; i++) b[i] = b[from - 1] + (b[to] - b[from - 1]) * (v[i] - v[from - 1]) / (v[to] - v[from - 1]);
            }
            double max = 0; int k = 0;
            for (int i = 0; i < n; i++) max = Math.Max(max, b[i] + o[i]);
            while (k < n && !(b[k] + o[k] >= max - 1)) k++;
            if (k == n) return none;
            for (int i = Math.Max(1, to + 1); i <= k; i++) if (v[i] >= 700 && b[i] - b[i - 1] > 3 * Step) return none;
            double mhz = falls == 1 && k >= from && k < to ? Math.Round(max / Grid) * Grid : Math.Round(max);
            return mhz >= 500 && mhz <= 4000 && v[k] >= 600 && v[k] <= 1100 ? new CardState { MHz = mhz, Volt = v[k] / 1000 } : none;
        }

        // The same for a slot of this card. Read only, straight from the profile file, also when a host does the switching.
        public static CardState Highest(int slot)
        {
            var c = ReadCard();
            if (slot > 0) foreach (var p in Profiles(c == null ? "" : c.GpuId)) if (p.Slot == slot) return p.Max;
            return new CardState();
        }

        // 1–5, 0 = the card shows something that is not saved. When two profiles are the same, the one chosen last wins.
        public static int Active(CardSettings c, List<SavedProfile> all, int lastChosen)
        {
            int best = 0, bestRank = -1; double bestDiff = double.MaxValue;
            foreach (var p in all)
            {
                int same = 0; bool ok = true; double diff = 0;
                Action<int?, int, uint, int> cmp = (saved, now, flag, tol) => { if (saved == null || (c.Flags & flag) == 0) return; if (Math.Abs((long)saved.Value - now) <= tol) same++; else ok = false; };
                bool curve = p.CurveOffset != null && c.CurveOffset.Length > 0;
                if (curve)
                {
                    if (p.CurveOffset.Length != c.CurveOffset.Length) ok = false;
                    else { double d = 0; for (int i = 0; i < p.CurveOffset.Length; i++) d += Math.Abs(p.CurveOffset[i] - c.CurveOffset[i]); diff = d / p.CurveOffset.Length; if (diff < CurveTolerance) same++; else ok = false; }
                }
                else cmp(p.CoreBoost, c.CoreBoost, FCoreBoost, 1000);
                cmp(p.PowerLimit, c.PowerLimit, FPower, 0);
                cmp(p.ThermalLimit, c.ThermalLimit, FThermal, 0);
                cmp(p.MemBoost, c.MemBoost, FMemBoost, 1000);
                cmp(p.CoreVoltBoost, c.CoreVoltBoost, FCoreVoltBoost, 0);
                cmp(p.CoreClock, c.CoreClock, FCoreClock, 1000);
                cmp(p.MemClock, c.MemClock, FMemClock, 1000);
                if (!ok || same == 0) continue;
                // The fan alone never rules a profile out (people change it by hand), it only decides between equal ones.
                bool fan = p.FanMode != null && (c.Flags & FFan) != 0 && (p.FanMode == 1) == c.FanAuto && (c.FanAuto || p.FanSpeed == c.FanSpeed);
                int rank = (fan ? 2 : 0) + (p.Slot == lastChosen ? 1 : 0);
                if (diff < bestDiff - .5 || (diff < bestDiff + .5 && rank > bestRank)) { best = p.Slot; bestRank = rank; bestDiff = diff; }
            }
            return best;
        }

        public static CardState Read(int lastChosen)
        {
            var s = new CardState(); var c = ReadCard();
            if (c == null) return s;
            var all = Profiles(c.GpuId);
            foreach (var p in all) s.Used |= 1 << (p.Slot - 1);
            s.Active = all.Count == 0 ? 0 : Active(c, all, lastChosen);
            ReadSensors(s);
            return s;
        }
    }
}
