using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace GpuProfileSwitch
{
    // One key on the Stream Deck.
    sealed class Key
    {
        public readonly Selection Sel = new Selection();
        public readonly Queue<double> Presses = new Queue<double>();
        public string BoostSetting = "auto", Shown;
        public bool Percent; public double Original;       // clock in percent of this clock (MHz)
        public bool VoltPreview;                            // the voltage already while the profile is only selected
        public readonly ValueView View = new ValueView();
        public readonly MarkView Mark = new MarkView();
        public int Arrow;                                   // the selected profile against the one shown before the press
        public int MaxSlot = -1; public double MaxAt; public CardState Max;
    }

    // Connects to the Stream Deck and draws. One loop: asleep without a visible key, one look per second at rest (with a
    // host only when it signals), ten pictures per second while the ring is moving.
    static class Plugin
    {
        const string ActionId = "de.hendrik4k.gpuprofile.switch";
        const int FrameMs = 100;
        static ClientWebSocket ws;
        static readonly object sendLock = new object(), gate = new object();
        static readonly Dictionary<string, Key> keys = new Dictionary<string, Key>();
        static readonly AutoResetEvent wake = new AutoResetEvent(false);
        static readonly JavaScriptSerializer json = new JavaScriptSerializer();
        static readonly Stopwatch clock = Stopwatch.StartNew();
        static double Now { get { return clock.Elapsed.TotalSeconds; } }
        static string host = HostNames.Default;
        static bool de, dry;
        static volatile bool recheck = true;

        [STAThread]
        static int Main(string[] args)
        {
            Func<string, string> val = n => { int i = Array.IndexOf(args, n); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; };
            if (val("--setup") != null) return Switcher.Setup(val("--setup"));
            if (val("--remove") != null) return Switcher.Remove();
            if (val("--preview") != null) { Tile.Preview(val("--preview"), Array.IndexOf(args, "de") >= 0); return 0; }
            if (val("--icons") != null) { Tile.Icons(val("--icons")); return 0; }
            int port; string uuid = val("-pluginUUID"), reg = val("-registerEvent");
            if (!int.TryParse(val("-port"), out port) || uuid == null || reg == null) return 2;
            host = val("-host") ?? host; dry = Array.IndexOf(args, "-dry") >= 0;   // tests only: another host name, never switch for real
            try
            {
                var info = json.Deserialize<Dictionary<string, object>>(val("-info") ?? "{}"); object app, lang;
                if (info.TryGetValue("application", out app) && ((Dictionary<string, object>)app).TryGetValue("language", out lang)) de = (string)lang == "de";
            }
            catch { }
            try
            {
                ws = new ClientWebSocket(); ws.Options.Proxy = null;
                ws.ConnectAsync(new Uri("ws://127.0.0.1:" + port), CancellationToken.None).Wait();
                Send(Obj("event", reg, "uuid", uuid));
                new Thread(Loop) { IsBackground = true }.Start();
                Receive();
            }
            catch { }
            return 0;   // the Stream Deck closed the connection
        }

        static Dictionary<string, object> Obj(params object[] kv) { var d = new Dictionary<string, object>(); for (int i = 0; i < kv.Length; i += 2) d[(string)kv[i]] = kv[i + 1]; return d; }

        static void Send(object o)
        {
            var b = Encoding.UTF8.GetBytes(json.Serialize(o));
            lock (sendLock) try { ws.SendAsync(new ArraySegment<byte>(b), WebSocketMessageType.Text, true, CancellationToken.None).Wait(); } catch { Environment.Exit(0); }
        }

        static void Receive()
        {
            var buf = new byte[16384];
            while (ws.State == WebSocketState.Open)
                using (var ms = new MemoryStream())
                {
                    WebSocketReceiveResult r;
                    do { r = ws.ReceiveAsync(new ArraySegment<byte>(buf), CancellationToken.None).Result; if (r.MessageType == WebSocketMessageType.Close) return; ms.Write(buf, 0, r.Count); } while (!r.EndOfMessage);
                    try { Event(json.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(ms.ToArray()))); } catch { }
                }
        }

        static void Event(Dictionary<string, object> e)
        {
            object o; string ev = (string)e["event"], ctx = e.TryGetValue("context", out o) ? o as string : null;
            if (ctx == null || !e.TryGetValue("action", out o) || (string)o != ActionId) return;
            var pay = e.TryGetValue("payload", out o) ? o as Dictionary<string, object> : null;
            switch (ev)
            {
                case "willAppear": lock (gate) keys[ctx] = new Key(); Settings(ctx, pay); recheck = true; break;
                case "didReceiveSettings": Settings(ctx, pay); break;
                case "willDisappear": lock (gate) keys.Remove(ctx); break;
                case "keyDown": lock (gate) { Key k; if (keys.TryGetValue(ctx, out k)) k.Presses.Enqueue(Now); } break;
                case "propertyInspectorDidAppear": ThreadPool.QueueUserWorkItem(delegate { Report(ctx, ""); }); return;
                case "sendToPlugin":
                    string what = pay != null && pay.TryGetValue("do", out o) ? o as string : null;
                    if (what != "setup" && what != "remove") return;
                    // Only after the click on the button; Windows shows its own question.
                    ThreadPool.QueueUserWorkItem(delegate { int r = Switcher.Elevate("--" + what); recheck = true; wake.Set(); Report(ctx, what + ":" + r); });
                    return;
            }
            wake.Set();
        }

        static void Report(string ctx, string result)
        {
            var c = Afterburner.ReadCard(); var s = new CardState(); if (c != null) Afterburner.ReadSensors(s);
            Send(Obj("event", "sendToPropertyInspector", "action", ActionId, "context", ctx, "payload",
                     Obj("ready", Switcher.Ready(), "installed", Afterburner.Folder() != null, "running", c != null, "profiles", c == null ? 0 : Afterburner.Profiles(c.GpuId).Count, "voltage", s.VoltText(false) != null, "host", HostReader.Present(host), "result", result)));
        }

        static void Settings(string ctx, Dictionary<string, object> pay)
        {
            object o; if (pay == null || !pay.TryGetValue("settings", out o)) return;
            var s = o as Dictionary<string, object>; if (s == null) return;
            lock (gate)
            {
                Key k; if (!keys.TryGetValue(ctx, out k)) return;
                double sec; string t = s.TryGetValue("seconds", out o) ? Convert.ToString(o, CultureInfo.InvariantCulture) : "";
                k.Sel.FillSec = double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out sec) ? Math.Max(1, Math.Min(10, sec)) : 3;
                k.BoostSetting = s.TryGetValue("boost", out o) ? Convert.ToString(o, CultureInfo.InvariantCulture) : "auto";
                k.Percent = s.TryGetValue("percent", out o) && o is bool && (bool)o;
                k.VoltPreview = s.TryGetValue("voltPreview", out o) && o is bool && (bool)o;
                k.Original = s.TryGetValue("original", out o) && double.TryParse(Convert.ToString(o, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out sec) ? sec : 0;
            }
        }

        static void Loop()
        {
            EventWaitHandle visible = null, changed = null;
            var state = new CardState(); double readAt = -100; int lastChosen = 0; bool ready = false;
            string bad = de ? "Nicht gewechselt" : "Not switched";
            while (true)
            {
                KeyValuePair<string, Key>[] now;
                lock (gate) { now = new KeyValuePair<string, Key>[keys.Count]; ((ICollection<KeyValuePair<string, Key>>)keys).CopyTo(now, 0); }
                if (now.Length == 0)
                {
                    if (visible != null) { visible.Dispose(); visible = null; }
                    if (changed != null) { changed.Dispose(); changed = null; }
                    readAt = -100;
                    wake.WaitOne();
                    continue;
                }
                bool fresh = visible == null;
                if (fresh) try { visible = new EventWaitHandle(false, EventResetMode.AutoReset, host + ".Visible"); } catch { }

                // A host goes first. While it exists nothing is switched past it, not even when it does not answer.
                bool hosted = HostReader.Present(host);
                if (hosted && changed == null) try { EventWaitHandle.TryOpenExisting(host + ".Changed", out changed); } catch { }
                if (!hosted && changed != null) { changed.Dispose(); changed = null; }
                if (hosted && fresh && changed != null) { changed.WaitOne(0); changed.WaitOne(1500); }
                bool locked = Locked();
                if (hosted) state = HostReader.Read(host) ?? new CardState { Blocked = de ? "Kurz warten" : "Please wait" };
                else
                {
                    bool waiting = false; foreach (var k in now) waiting |= k.Value.Sel.Waiting;
                    if (recheck) { recheck = false; ready = Switcher.Ready(); }
                    if (Now - readAt >= (waiting ? .3 : .95)) { readAt = Now; state = Afterburner.Read(lastChosen); }
                    state.Blocked = state.Active < 0 ? "Afterburner " + (de ? "aus" : "off") : !ready && !dry ? (de ? "Erst einrichten" : "Setup needed") : "";
                }
                if (locked) state.Blocked = de ? "PC gesperrt" : "PC locked";

                bool moving = false; double hint = double.MaxValue;
                foreach (var kv in now)
                {
                    var k = kv.Value; var s = k.Sel;
                    while (true)
                    {
                        double at;
                        lock (gate) { if (k.Presses.Count == 0) break; at = k.Presses.Dequeue(); }
                        Switch(s, s.Step(at, state, bad), at, hosted, bad, ref lastChosen);   // first what was due before the press
                        int before = s.Pick != 0 ? s.Pick : Math.Max(0, state.Active), old = s.Pick;
                        s.Press(at, state);
                        if (s.Pick != old && s.Pick != 0) k.Arrow = MarkView.Compare(Afterburner.Highest(before), Afterburner.Highest(s.Pick));
                    }
                    double t = Now;
                    Switch(s, s.Step(t, state, bad), t, hosted, bad, ref lastChosen);
                    int boost; if (k.BoostSetting == "auto") boost = state.Boost; else int.TryParse(k.BoostSetting, out boost);
                    int card = Math.Max(0, state.Active), slot = s.Pick != 0 ? s.Pick : card;
                    var values = state;     // measured, or the saved maximum of the shown profile
                    if (s.Preview)
                    {
                        if (k.MaxSlot != slot || t - k.MaxAt >= 1) { k.Max = Afterburner.Highest(slot); k.MaxSlot = slot; k.MaxAt = t; }
                        values = k.Max;
                    }
                    string percent = k.Percent ? values.PercentText(k.Original) : null;
                    var mode = s.HintText != "" ? TileMode.Hint : state.Active < 0 && state.MHzText == null ? TileMode.Off : TileMode.Normal;
                    k.View.Set(t, new Values { Clock = percent ?? values.MHzText, Unit = percent != null ? "%" : "MHz", Volt = values.VoltText(de), Large = s.Preview && !k.VoltPreview }, s.Preview, mode != TileMode.Normal);
                    bool red = boost != 0 && slot == boost;
                    k.Mark.Set(t, s.Pick != 0 ? k.Arrow : 0, slot, red, mode == TileMode.Off);
                    var d = new TileData { Mode = mode, Pick = slot, Active = card,
                                           Boost = red, Arrow = k.Mark.Arrow, OldArrow = k.Mark.OldArrow, OldBoost = k.Mark.OldBoost, Slide = k.Mark.Slide(t), Direction = k.Mark.Direction,
                                           RingBoost = boost != 0 && card == boost, Progress = s.Ring(t), LoadAlpha = s.LoadAlpha(t), RestAlpha = s.RestAlpha(t), V = k.View.Shown(t), From = k.View.From(t), To = k.View.To(t),
                                           Hint = s.HintText };
                    string sig = d.Signature;
                    if (sig != k.Shown) { k.Shown = sig; Send(Obj("event", "setImage", "context", kv.Key, "payload", Obj("image", "data:image/png;base64," + Tile.Base64(d), "target", 0))); }
                    moving |= s.Moving(t) || k.View.Moving(t) || k.Mark.Moving(t); hint = Math.Min(hint, s.HintLeft(t));
                }
                int ms = moving ? FrameMs : locked ? 5000 : hosted ? 2000 : 1000;
                if (hint * 1000 < ms) ms = (int)(hint * 1000) + 5;
                WaitHandle.WaitAny(changed != null && !moving ? new WaitHandle[] { wake, changed } : new WaitHandle[] { wake }, ms);
            }
        }

        static void Switch(Selection s, int slot, double now, bool hosted, string bad, ref int lastChosen)
        {
            if (slot == 0) return;
            lastChosen = slot;
            if (hosted ? HostReader.Ask(host, slot) : dry || Switcher.Run(slot)) return;
            s.Failed(bad, now); recheck = true;
        }

        [DllImport("wtsapi32.dll", SetLastError = true)] static extern bool WTSQuerySessionInformation(IntPtr server, int session, int cls, out IntPtr buf, out int bytes);
        [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(IntPtr p);
        // WTSSessionInfoEx, SessionFlags 0 = locked.
        static bool Locked()
        {
            IntPtr b; int n;
            if (!WTSQuerySessionInformation(IntPtr.Zero, -1, 25, out b, out n)) return false;
            try { return n >= 20 && Marshal.ReadInt32(b, 0) == 1 && Marshal.ReadInt32(b, 16) == 0; } finally { WTSFreeMemory(b); }
        }
    }
}
