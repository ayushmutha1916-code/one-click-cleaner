// Runs the real engine against a throwaway folder tree. Usage: Tests.exe <empty work folder> [picture.png]
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using OneClickCleaner;

static class Tests
{
    static int failed;
    static string root, local, roaming, temp, outside;

    static void Check(string what, bool ok)
    {
        Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what);
        if (!ok) failed++;
    }

    static string Make(string path, int ageDays)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllBytes(path, new byte[2048]);
        DateTime t = DateTime.Now.AddDays(-ageDays);
        File.SetCreationTime(path, t);
        File.SetLastWriteTime(path, t);
        return path;
    }

    // Folder dates change whenever something is added, so age them last, deepest first.
    static void Age(string dir, int days)
    {
        foreach (string d in Directory.GetDirectories(dir))
            if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) == 0) Age(d, days);
        Directory.SetCreationTime(dir, DateTime.Now.AddDays(-days));
        Directory.SetLastWriteTime(dir, DateTime.Now.AddDays(-days));
    }

    static int closeCalls;

    static List<Result> Clean(bool dry, AppState chromeState = AppState.Closed, bool closes = true)
    {
        var p = new Places { Local = local, Roaming = roaming, Temp = temp };
        return new Cleaner(p, dry, name => name == "chrome" ? chromeState : AppState.Closed,
            name => { closeCalls++; return closes; }).Run();
    }

    static string[] Snapshot()
    {
        return Directory.GetFileSystemEntries(root, "*", SearchOption.AllDirectories).OrderBy(x => x).ToArray();
    }

    [STAThread]
    static int Main(string[] args)
    {
        root = Path.GetFullPath(args[0]);
        if (Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any())
        {
            Console.WriteLine("Work folder must be empty: " + root);
            return 2;
        }
        local = Path.Combine(root, "Local"); roaming = Path.Combine(root, "Roaming");
        temp = Path.Combine(local, "Temp"); outside = Path.Combine(root, "Outside");

        string chrome = Path.Combine(local, @"Google\Chrome\User Data");
        string prefs = Make(Path.Combine(chrome, @"Profile 1\Preferences"), 0);
        string cookies = Make(Path.Combine(chrome, @"Profile 1\Network\Cookies"), 90);
        string logins = Make(Path.Combine(chrome, @"Profile 1\Login Data"), 90);
        string history = Make(Path.Combine(chrome, @"Profile 1\History"), 90);
        string offline = Make(Path.Combine(chrome, @"Profile 1\IndexedDB\site\1.ldb"), 90);
        string cache = Make(Path.Combine(chrome, @"Profile 1\Cache\Cache_Data\f_1"), 0);
        string notProfile = Make(Path.Combine(chrome, @"Other\Cache\x"), 90);

        string codeCache = Make(Path.Combine(roaming, @"Code\CachedExtensionVSIXs\a.vsix"), 0);
        string codeSettings = Make(Path.Combine(roaming, @"Code\User\settings.json"), 90);
        string codeBackup = Make(Path.Combine(roaming, @"Code\Backups\unsaved"), 90);

        string pipOld = Make(Path.Combine(local, @"pip\cache\http\a"), 5);
        File.SetAttributes(pipOld, FileAttributes.ReadOnly);
        string pipNew = Make(Path.Combine(local, @"pip\cache\http\b"), 0);
        string wheel = Make(Path.Combine(local, @"pip\cache\wheels\ab\dlib.whl"), 90);
        string tScript = Make(Path.Combine(temp, "notes.py"), 10);
        string dBlend = Make(Path.Combine(temp, @"blender_x\scene.blend"), 10);
        string npmOld = Make(Path.Combine(local, @"npm-cache\_cacache\c"), 5);
        string npx = Make(Path.Combine(local, @"npm-cache\_npx\tool\index.js"), 90);

        string tOld = Make(Path.Combine(temp, "old.tmp"), 10);
        string tNew = Make(Path.Combine(temp, "new.tmp"), 0);
        string tDoc = Make(Path.Combine(temp, "Proposal.docx"), 10);
        string tUnzipped = Make(Path.Combine(temp, "unzipped.tmp"), 400);
        File.SetCreationTime(tUnzipped, DateTime.Now);
        string tLocked = Make(Path.Combine(temp, "locked.tmp"), 10);
        string dOld = Make(Path.Combine(temp, @"oldapp\sub\x.bin"), 10);
        string dMixed = Make(Path.Combine(temp, @"mixed\old.bin"), 10);
        Make(Path.Combine(temp, @"mixed\deep\new.bin"), 0);
        string dDoc = Make(Path.Combine(temp, @"7zO1\deep\Accounts.xlsx"), 10);
        string dDb = Make(Path.Combine(temp, @"practice\register.db"), 10);
        string dPytest = Make(Path.Combine(temp, @"pytest-of-me\t0\test.db"), 10);
        string dGit = Make(Path.Combine(temp, @"repo\.git\HEAD"), 10);
        string dClaude = Make(Path.Combine(temp, @"claude\s\1\scratch.txt"), 90);
        string dOpen = Make(Path.Combine(temp, @"openfile\first.bin"), 10);
        string dOpen2 = Make(Path.Combine(temp, @"openfile\second.bin"), 10);
        string dRunData = Make(Path.Combine(temp, @"running\data.bin"), 10);
        string exe = Path.Combine(temp, @"running\ping.exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "ping.exe"), exe);
        File.SetCreationTime(exe, DateTime.Now.AddDays(-10));
        File.SetLastWriteTime(exe, DateTime.Now.AddDays(-10));
        string precious = Make(Path.Combine(outside, "precious.txt"), 90);
        Make(Path.Combine(temp, @"haslink\x.bin"), 10);
        Run("cmd.exe", "/c mklink /J \"" + Path.Combine(temp, @"haslink\jump") + "\" \"" + outside + "\"");
        Run("cmd.exe", "/c mklink /J \"" + Path.Combine(temp, "toplink") + "\" \"" + outside + "\"");
        Run("cmd.exe", "/c mklink /J \"" + Path.Combine(local, @"pip\cache\http\jump") + "\" \"" + outside + "\"");
        Check("junctions were created for the test", Directory.Exists(Path.Combine(temp, @"haslink\jump"))
            && Directory.Exists(Path.Combine(local, @"pip\cache\http\jump")));
        foreach (string d in Directory.GetDirectories(temp))
            if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) == 0) Age(d, 10);

        string[] before = Snapshot();
        List<Result> dry = Clean(true);
        Check("dry run deletes nothing", before.SequenceEqual(Snapshot()));

        List<Result> withChrome = null;
        // Working folder is elsewhere, so only the loaded program itself can protect its folder.
        Process running = Process.Start(new ProcessStartInfo(exe, "-n 60 127.0.0.1")
            { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = root });
        try
        {
            using (File.Open(tLocked, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (File.Open(dOpen2, FileMode.Open, FileAccess.Read, FileShare.Read))
                withChrome = Clean(false, AppState.Open);
            Check("running program's folder stays whole", File.Exists(exe) && File.Exists(dRunData));
        }
        finally { running.Kill(); running.WaitForExit(); }

        Result c = withChrome.First(x => x.Name == "Chrome cache");
        Check("Chrome open: cache kept and reported", File.Exists(cache) && c.OpenApp == "Chrome" && c.Kept == 2048 && c.Freed == 0);
        Check("locked temp file is left alone", File.Exists(tLocked));
        Check("folder with an open file stays whole", File.Exists(dOpen) && File.Exists(dOpen2));

        Clean(false, AppState.Automated);
        Check("Chrome used by a script: cache kept, never closed", File.Exists(cache) && closeCalls == 0);
        Clean(true, AppState.Background);
        Check("dry run never closes background Chrome", File.Exists(cache) && closeCalls == 0);
        c = Clean(false, AppState.Background, false).First(x => x.Name == "Chrome cache");
        Check("background Chrome that will not close: cache kept", File.Exists(cache) && c.OpenApp == "Chrome" && c.ClosedApp == null);
        c = Clean(false, AppState.Background).First(x => x.Name == "Chrome cache");
        Check("background Chrome closed first, then cache cleared", !File.Exists(cache) && c.ClosedApp == "Chrome" && c.Freed == 2048);
        Make(cache, 0);
        Clean(false);
        Check("Chrome closed: cache cleared", !File.Exists(cache));
        BrowserStates();
        Check("Chrome logins, cookies, history, site data kept",
            new[] { prefs, cookies, logins, history, offline, notProfile }.All(File.Exists));
        Check("VS Code cache cleared, settings and unsaved files kept",
            !File.Exists(codeCache) && File.Exists(codeSettings) && File.Exists(codeBackup));
        Check("old pip and npm downloads cleared (read-only too)", !File.Exists(pipOld) && !File.Exists(npmOld));
        Check("recent pip download and npx tools kept", File.Exists(pipNew) && File.Exists(npx));
        Check("old temp file and folder cleared", !File.Exists(tOld) && !Directory.Exists(Path.Combine(temp, "oldapp")));
        Check("old test leftovers cleared even with a .db inside", !File.Exists(dPytest));
        Check("recent or just-unzipped temp files kept", File.Exists(tNew) && File.Exists(tUnzipped));
        Check("old folder with one recent file kept whole", File.Exists(dMixed));
        Check("documents and databases in temp kept", File.Exists(tDoc) && File.Exists(dDoc) && File.Exists(dDb));
        Check("scripts and project files in temp kept", File.Exists(tScript) && File.Exists(dBlend));
        Check("packages built on this machine kept", File.Exists(wheel));
        Check("git repo in temp kept", File.Exists(dGit));
        Check("Claude session files kept", File.Exists(dClaude));
        Check("folder with a link cleared, link target untouched",
            !Directory.Exists(Path.Combine(temp, "haslink")) && File.Exists(precious));
        Check("once released, the open and running folders clear",
            !File.Exists(dOpen) && !File.Exists(exe) && !File.Exists(tLocked));
        Check("nothing half-deleted is left behind", !Directory.GetDirectories(temp, "*one-click-deleting").Any());
        Check("dry run predicted some space", dry.Sum(x => x.Freed) > 0);

        if (args.Length > 1) Picture(args[1]);
        Console.WriteLine(failed == 0 ? "ALL PASSED" : failed + " FAILED");
        return failed == 0 ? 0 : 1;
    }

    static void BrowserStates()
    {
        const string plain = "\"chrome.exe\" --single-argument https://example.com";
        Check("no window: background", Browser.Classify(new[] { plain }, false) == AppState.Background);
        Check("any window: open", Browser.Classify(new[] { plain }, true) == AppState.Open);
        Check("headless or scripted: automated", Browser.Classify(new[] { plain, "chrome.exe --headless=new" }, false) == AppState.Automated);
        Check("unreadable command line: treated as open", Browser.Classify(new string[] { null }, false) == AppState.Open);

        // A separate Chrome with its own empty profile. The real one is never touched.
        string chrome = @"C:\Program Files\Google\Chrome\Application\chrome.exe";
        if (!File.Exists(chrome)) { Console.WriteLine("SKIP  real Chrome close: Chrome not installed"); return; }
        using (Process p = Process.Start(new ProcessStartInfo(chrome, "--user-data-dir=\"" + Path.Combine(root, "profile")
            + "\" --no-startup-window --keep-alive-for-test --no-first-run --no-default-browser-check") { UseShellExecute = false }))
        {
            bool stayed = !p.WaitForExit(3000);
            Browser.AskToClose(new[] { p.Id });
            Check("a real windowless Chrome closes itself when asked", stayed && p.WaitForExit(15000));
            if (!p.HasExited) p.Kill();
        }
    }

    // Draws the finished dialog with sample numbers.
    static void Picture(string path)
    {
        Application.EnableVisualStyles();
        const long GB = 1L << 30, MB = 1L << 20;
        var sample = new List<Result>
        {
            new Result { Name = "Chrome cache", Freed = 7 * GB, ClosedApp = "Chrome" },
            new Result { Name = "Edge cache", Kept = 400 * MB, OpenApp = "Edge", State = AppState.Open },
            new Result { Name = "VS Code cache", Freed = 2600 * MB },
            new Result { Name = "Python downloads (pip)", Freed = 6880 * MB },
            new Result { Name = "Temporary files", Freed = 1500 * MB }
        };
        using (var f = new PreviewForm())
        {
            f.Show();
            f.ShowResults(sample, 3 * GB, 245 * GB);
            Application.DoEvents();
            using (var b = new Bitmap(f.Width, f.Height))
            {
                f.DrawToBitmap(b, new Rectangle(0, 0, f.Width, f.Height));
                b.Save(path);
            }
        }
    }

    class PreviewForm : MainForm
    {
        public PreviewForm() : base(false) { }
        protected override void OnShown(EventArgs e) { } // never start a real clean from a test
    }

    static void Run(string file, string arguments)
    {
        using (Process p = Process.Start(new ProcessStartInfo(file, arguments) { UseShellExecute = false, CreateNoWindow = true }))
            p.WaitForExit();
    }
}
