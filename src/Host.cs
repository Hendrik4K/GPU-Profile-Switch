using System;
using System.IO.MemoryMappedFiles;
using System.Text;
using System.Threading;

namespace GpuProfileSwitch
{
    // What is known about the card right now, from Afterburner itself or from a host program (Host.cs).
    sealed class CardState
    {
        public int Active = -1;                             // 1–5 = this profile is on the card, 0 = other values, -1 = not readable
        public int Used;                                    // bit 0 = profile 1 is saved, bit 1 = profile 2 ...
        public int Boost;                                   // the profile a host calls "boost", 0 = none
        public double MHz = double.NaN, Volt = double.NaN;  // measured, NaN = no reading
        public string Blocked = "";                         // why nothing can be switched right now
        public string Error = "";                           // a host reports that the last switch failed

        public bool IsUsed(int slot) { return slot >= 1 && slot <= 5 && (Used & (1 << (slot - 1))) != 0; }
        static readonly System.Globalization.CultureInfo De = System.Globalization.CultureInfo.GetCultureInfo("de-DE"), En = System.Globalization.CultureInfo.InvariantCulture;
        public string MHzText { get { return double.IsNaN(MHz) || MHz <= 0 || MHz > 9999 ? null : MHz.ToString("0", En); } }
        // Clock in percent of the card's original clock. It is only the clock, not the speed in games and not the power limit.
        public string PercentText(double original) { return MHzText == null || !(original >= 100 && original <= 9999) ? null : Math.Round(MHz / original * 100).ToString("0", En); }
        public string VoltText(bool de) { return double.IsNaN(Volt) || Volt <= 0 || Volt > 5 ? null : Volt.ToString("0.000", de ? De : En); }
    }

    // Optional: another program that manages the profiles itself can take over reading and switching (docs\host-interface.md).
    // Everything stays in the memory of this Windows session. As long as a host is running, the plugin never switches on its own.
    static class HostNames
    {
        public const string Default = @"Local\GpuProfileSwitch.Host";
        public const int Size = 512, Magic = 0x48535047, TextMax = 100, DeadSec = 6;   // "GPSH"
        public const int OActive = 16, OUsed = 20, OBoost = 24, OMHz = 32, OVolt = 40, OBlocked = 48, OError = 256;
    }

    // Host side.
    sealed class HostWriter : IDisposable
    {
        readonly string name;
        readonly MemoryMappedFile map, req;
        readonly MemoryMappedViewAccessor acc, reqAcc;
        readonly EventWaitHandle changed;
        public readonly EventWaitHandle Request;
        string last;
        int seq;

        public HostWriter(string name)
        {
            this.name = name;
            map = MemoryMappedFile.CreateOrOpen(name, HostNames.Size); acc = map.CreateViewAccessor();
            req = MemoryMappedFile.CreateOrOpen(name + ".Slot", 16); reqAcc = req.CreateViewAccessor();
            Request = new EventWaitHandle(false, EventResetMode.AutoReset, name + ".Request");
            changed = new EventWaitHandle(false, EventResetMode.AutoReset, name + ".Changed");
        }

        // Is a key on screen? The plugin holds this event open only then.
        public bool Visible
        {
            get
            {
                EventWaitHandle e;
                try { if (!EventWaitHandle.TryOpenExisting(name + ".Visible", out e)) { last = null; return false; } } catch { return false; }
                e.Dispose(); return true;
            }
        }

        // The profile somebody picked on the key, 0 = none. Every pick is returned once.
        public int TakeRequest() { int s = reqAcc.ReadInt32(0); reqAcc.Write(0, 0); return s >= 1 && s <= 5 ? s : 0; }

        // Call it about once a second while Visible. The event wakes the plugin only when something visible has changed.
        public bool Write(CardState s)
        {
            string now = s.Active + "|" + s.Used + "|" + s.Boost + "|" + s.MHzText + "|" + s.VoltText(false) + "|" + s.Blocked + "|" + s.Error;
            bool other = now != last;
            seq |= 1; acc.Write(4, seq); Thread.MemoryBarrier();   // odd = being written
            if (other)
            {
                acc.Write(HostNames.OActive, s.Active); acc.Write(HostNames.OUsed, s.Used); acc.Write(HostNames.OBoost, s.Boost);
                acc.Write(HostNames.OMHz, s.MHz); acc.Write(HostNames.OVolt, s.Volt);
                Text(HostNames.OBlocked, s.Blocked); Text(HostNames.OError, s.Error);
            }
            acc.Write(8, DateTime.UtcNow.Ticks); acc.Write(0, HostNames.Magic);
            Thread.MemoryBarrier(); seq++; acc.Write(4, seq);
            last = now;
            if (other) changed.Set();
            return other;
        }

        void Text(int o, string t)
        {
            var b = Encoding.Unicode.GetBytes(t.Length > HostNames.TextMax ? t.Substring(0, HostNames.TextMax) : t);
            acc.Write(o, b.Length); acc.WriteArray(o + 4, b, 0, b.Length);
        }

        public void Dispose()
        {
            try { acc.Write(8, 0L); changed.Set(); } catch { }
            changed.Dispose(); Request.Dispose(); acc.Dispose(); map.Dispose(); reqAcc.Dispose(); req.Dispose();
        }
    }

    // Plugin side.
    static class HostReader
    {
        public static bool Present(string name)
        {
            EventWaitHandle e;
            try { if (!EventWaitHandle.TryOpenExisting(name + ".Request", out e)) return false; } catch { return true; }
            e.Dispose(); return true;
        }

        // null = no host, or it has not written for DeadSec seconds.
        public static CardState Read(string name)
        {
            try
            {
                using (var map = MemoryMappedFile.OpenExisting(name, MemoryMappedFileRights.Read))
                using (var acc = map.CreateViewAccessor(0, HostNames.Size, MemoryMappedFileAccess.Read))
                    for (int i = 0; i < 20; i++)
                    {
                        int f = acc.ReadInt32(4);
                        if ((f & 1) != 0 || acc.ReadInt32(0) != HostNames.Magic) { Thread.Sleep(5); continue; }
                        Thread.MemoryBarrier();
                        long t = acc.ReadInt64(8);
                        var s = new CardState { Active = acc.ReadInt32(HostNames.OActive), Used = acc.ReadInt32(HostNames.OUsed), Boost = acc.ReadInt32(HostNames.OBoost),
                                                MHz = acc.ReadDouble(HostNames.OMHz), Volt = acc.ReadDouble(HostNames.OVolt), Blocked = Text(acc, HostNames.OBlocked), Error = Text(acc, HostNames.OError) };
                        Thread.MemoryBarrier();
                        if (acc.ReadInt32(4) != f) continue;
                        return Math.Abs((DateTime.UtcNow.Ticks - t) / (double)TimeSpan.TicksPerSecond) > HostNames.DeadSec ? null : s;
                    }
            }
            catch { }
            return null;
        }

        static string Text(MemoryMappedViewAccessor acc, int o)
        {
            int n = Math.Max(0, Math.Min(HostNames.TextMax * 2, acc.ReadInt32(o)));
            var b = new byte[n]; acc.ReadArray(o + 4, b, 0, n);
            return Encoding.Unicode.GetString(b);
        }

        public static bool Ask(string name, int slot)
        {
            try
            {
                using (var map = MemoryMappedFile.OpenExisting(name + ".Slot", MemoryMappedFileRights.ReadWrite))
                using (var acc = map.CreateViewAccessor(0, 16)) acc.Write(0, slot);
                using (var e = EventWaitHandle.OpenExisting(name + ".Request")) e.Set();
                return true;
            }
            catch { return false; }
        }
    }
}
