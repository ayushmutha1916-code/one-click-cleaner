// Tells an open app from one that is only idling in the background, and closes the idling kind cleanly.
// Chrome and Edge often keep running after their last window is closed.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;

namespace OneClickCleaner
{
    public enum AppState
    {
        Closed,
        Background, // running, but with no window: safe to close
        Open,       // has a window, even a minimised one
        Automated   // started by a script or another program with special switches
    }

    public static class Browser
    {
        // A browser started with any of these is doing a job for some program, even with no window.
        static readonly string[] AutomationSwitches =
            { "--headless", "--remote-debugging", "--user-data-dir", "--enable-automation" };

        public static AppState Check(string process)
        {
            List<int> ids = Ids(process);
            if (ids.Count == 0) return AppState.Closed;
            return Classify(MainProcesses(process).Values, Windows(ids, true).Count > 0);
        }

        // An unreadable command line counts as open: when unsure, leave the app alone.
        public static AppState Classify(ICollection<string> mainCommandLines, bool hasWindow)
        {
            if (hasWindow || mainCommandLines.Count == 0 || mainCommandLines.Any(string.IsNullOrEmpty))
                return AppState.Open;
            return mainCommandLines.Any(line => AutomationSwitches.Any(line.Contains))
                ? AppState.Automated : AppState.Background;
        }

        // True once every process of a background-only app has gone. Never forces it.
        public static bool CloseBackground(string process)
        {
            if (Check(process) != AppState.Background) return false;
            AskToClose(MainProcesses(process).Keys);
            return WaitUntil(() => Ids(process).Count == 0, 15);
        }

        // The same message Windows sends at sign-out, so the browser saves its state and exits by itself.
        public static void AskToClose(IEnumerable<int> mainProcessIds)
        {
            const uint QueryEndSession = 0x11, EndSession = 0x16, AbortIfHung = 2;
            var closeApp = new IntPtr(1);
            foreach (IntPtr window in Windows(mainProcessIds.ToList(), false))
            {
                IntPtr reply;
                SendMessageTimeout(window, QueryEndSession, IntPtr.Zero, closeApp, AbortIfHung, 3000, out reply);
                SendMessageTimeout(window, EndSession, new IntPtr(1), closeApp, AbortIfHung, 3000, out reply);
            }
        }

        public static bool WaitUntil(Func<bool> done, int seconds)
        {
            var clock = Stopwatch.StartNew();
            while (!done())
            {
                if (clock.Elapsed.TotalSeconds > seconds) return false;
                System.Threading.Thread.Sleep(200);
            }
            return true;
        }

        static List<int> Ids(string process)
        {
            Process[] found = Process.GetProcessesByName(process);
            List<int> ids = found.Select(p => p.Id).ToList();
            foreach (Process p in found) p.Dispose();
            return ids;
        }

        // Process id and command line of each browser's main process. Helpers carry a --type switch.
        static Dictionary<int, string> MainProcesses(string process)
        {
            var main = new Dictionary<int, string>();
            using (var search = new ManagementObjectSearcher(
                "SELECT ProcessId, CommandLine FROM Win32_Process WHERE Name = '" + process + ".exe'"))
            using (ManagementObjectCollection rows = search.Get())
                foreach (ManagementBaseObject row in rows)
                {
                    string line = (string)row["CommandLine"];
                    if (line == null || !line.Contains("--type=")) main[Convert.ToInt32(row["ProcessId"])] = line;
                }
            return main;
        }

        static List<IntPtr> Windows(ICollection<int> ids, bool visibleOnly)
        {
            var windows = new List<IntPtr>();
            EnumWindows((window, unused) =>
            {
                uint id;
                GetWindowThreadProcessId(window, out id);
                if (ids.Contains((int)id) && (!visibleOnly || IsWindowVisible(window))) windows.Add(window);
                return true;
            }, IntPtr.Zero);
            return windows;
        }

        delegate bool WindowVisitor(IntPtr window, IntPtr parameter);
        [DllImport("user32.dll")] static extern bool EnumWindows(WindowVisitor visitor, IntPtr parameter);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr window, uint message,
            IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr reply);
    }
}
