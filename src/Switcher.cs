using System;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;

namespace GpuProfileSwitch
{
    // Afterburner runs with admin rights, so "MSIAfterburner.exe -Profile2" would show a Windows prompt on every press.
    // Instead the user agrees once: the setup creates five Windows tasks. Each one can do exactly one thing, start
    // "MSIAfterburner.exe -ProfileN". No triggers; only administrators can change them, the user may only start them.
    static class Switcher
    {
        const string FolderName = "GPU Profile Switch";
        static string TaskName(int slot) { return "Afterburner Profile " + slot; }

        static dynamic Service() { dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")); s.Connect(); return s; }

        public static bool Ready()
        {
            try
            {
                string exe = Exe(); if (exe == null) return false;
                dynamic f = Service().GetFolder("\\" + FolderName);
                for (int i = 1; i <= 5; i++)
                {
                    dynamic a = f.GetTask(TaskName(i)).Definition.Actions.Item(1);
                    if (!string.Equals((string)a.Path, exe, StringComparison.OrdinalIgnoreCase) || (string)a.Arguments != "-Profile" + i) return false;
                }
                return true;
            }
            catch { return false; }
        }

        public static bool Run(int slot)
        {
            if (slot < 1 || slot > 5) return false;
            try { Service().GetFolder("\\" + FolderName).GetTask(TaskName(slot)).Run(null); return true; } catch { return false; }
        }

        static string Exe() { string d = Afterburner.Folder(); return d == null ? null : Path.Combine(d, "MSIAfterburner.exe"); }

        // A task with admin rights must not point to a program that anybody could replace.
        public static bool SafePlace(string exe)
        {
            foreach (var f in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
            {
                string d = Environment.GetFolderPath(f);
                if (d != "" && Path.GetFullPath(exe).StartsWith(d.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        // Called by a button in the key's settings: starts this program once more, Windows asks the user.
        public static int Elevate(string what)
        {
            try
            {
                var p = Process.Start(new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location, what + " " + WindowsIdentity.GetCurrent().User.Value) { UseShellExecute = true, Verb = "runas" });
                if (!p.WaitForExit(120000)) return 9;
                return p.ExitCode;
            }
            catch { return 8; }   // declined
        }

        public static int Setup(string sid)
        {
            string exe = Exe();
            if (exe == null) return 3;
            if (!SafePlace(exe)) return 4;
            var me = WindowsIdentity.GetCurrent();
            if (me.User.Value != sid) return 5;   // confirmed with another account: the tasks would run there, not here
            if (!new WindowsPrincipal(me).IsInRole(WindowsBuiltInRole.Administrator)) return 2;
            try
            {
                string sddl = "D:(A;;FA;;;BA)(A;;FA;;;SY)(A;;GRGX;;;" + sid + ")";
                dynamic s = Service(), f;
                try { f = s.GetFolder("\\" + FolderName); } catch { f = s.GetFolder("\\").CreateFolder(FolderName, sddl); }
                for (int i = 1; i <= 5; i++)
                {
                    dynamic d = s.NewTask(0);
                    d.RegistrationInfo.Description = "GPU Profile Switch: applies profile " + i + " of MSI Afterburner, only when the Stream Deck key asks for it.";
                    d.Principal.UserId = me.Name; d.Principal.LogonType = 3; d.Principal.RunLevel = 1;
                    d.Settings.AllowDemandStart = true; d.Settings.StartWhenAvailable = false; d.Settings.DisallowStartIfOnBatteries = false; d.Settings.StopIfGoingOnBatteries = false;
                    d.Settings.ExecutionTimeLimit = "PT2M"; d.Settings.MultipleInstances = 2;
                    dynamic a = d.Actions.Create(0);
                    a.Path = exe; a.Arguments = "-Profile" + i; a.WorkingDirectory = Path.GetDirectoryName(exe);
                    f.RegisterTaskDefinition(TaskName(i), d, 6, me.Name, null, 3, sddl);
                }
                return Ready() ? 0 : 6;
            }
            catch { return 6; }
        }

        public static int Remove()
        {
            try
            {
                dynamic s = Service(), f;
                try { f = s.GetFolder("\\" + FolderName); } catch { return 0; }
                for (int i = 1; i <= 5; i++) try { f.DeleteTask(TaskName(i), 0); } catch { }
                s.GetFolder("\\").DeleteFolder(FolderName, 0);
                return 0;
            }
            catch { return 6; }
        }
    }
}
