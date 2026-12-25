// The cleaning engine. No UI in here, so Tests.cs can run it against a fake folder tree.
// Built with the C# 5 compiler that ships with Windows: no string interpolation, no "?.".
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace OneClickCleaner
{
    public class Places
    {
        public string Local;
        public string Roaming;
        public string Temp;

        public static Places Real()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return new Places
            {
                Local = local,
                Roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                // Fixed path, not %TEMP%: a launcher can point %TEMP% somewhere unexpected.
                Temp = Path.Combine(local, "Temp")
            };
        }
    }

    public class Result
    {
        public string Name;
        public long Freed;      // bytes deleted (or that would be, in a dry run)
        public int Files;
        public long Kept;       // bytes left because the owning app is open
        public string OpenApp;  // set when the whole group was skipped for that reason
        public AppState State;
        public string ClosedApp; // set when a background-only app was closed first
        public int Busy;        // files or folders that were in use
    }

    public class Cleaner
    {
        const string DeletingSuffix = ".one-click-deleting";
        static readonly TimeSpan TempAge = TimeSpan.FromDays(3);
        static readonly TimeSpan PackageAge = TimeSpan.FromDays(1);
        static readonly TimeSpan DumpAge = TimeSpan.FromDays(7);

        // Temp entries that are never touched. "claude" holds the working files of Claude sessions.
        static readonly string[] TempKeep = { "claude" };

        // Test and browser leftovers: may hold database files, but never anyone's work.
        static readonly string[] TempDisposable =
            { "pytest-of-", "scoped_dir", "playwright_", "HeadlessEdge", "HeadlessChrome" };

        // A Temp entry holding one of these could be somebody's work, so it stays.
        static readonly HashSet<string> Documents = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".doc", ".docx", ".xls", ".xlsx", ".xlsm", ".ppt", ".pptx", ".pdf", ".csv", ".odt", ".ods",
            ".psd", ".ai", ".ipynb", ".db", ".sqlite", ".sqlite3", ".accdb", ".mdb", ".kdbx", ".pst",
            ".txt", ".md", ".rtf", ".htm", ".html", ".json", ".py", ".js", ".ts", ".ps1", ".sql", ".key", ".pem",
            ".png", ".jpg", ".jpeg", ".svg", ".mp4", ".mov", ".webm", ".mp3", ".wav", ".m4a",
            ".zip", ".rar", ".7z", ".blend", ".wfp", ".prproj", ".aep", ".dwg", ".wbk", ".asd"
        };

        static readonly HashSet<string> Binaries = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".exe", ".dll", ".pyd", ".node", ".ocx", ".sys"
        };

        static readonly string[] BrowserProfileCaches =
            { "Cache", "Code Cache", "GPUCache", "DawnGraphiteCache", "DawnWebGPUCache" };

        static readonly string[] BrowserSharedCaches =
            { "GrShaderCache", "ShaderCache", "GraphiteDawnCache" };

        readonly Places places;
        readonly bool dryRun;
        readonly Func<string, AppState> check;
        readonly Func<string, bool> closeBackground;

        public Cleaner(Places places, bool dryRun)
            : this(places, dryRun, Browser.Check, Browser.CloseBackground) { }

        public Cleaner(Places places, bool dryRun, Func<string, AppState> check, Func<string, bool> closeBackground)
        {
            this.places = places;
            this.dryRun = dryRun;
            this.check = check;
            this.closeBackground = closeBackground;
        }

        public List<Result> Run()
        {
            var jobs = new List<Func<Result>>
            {
                () => CleanApp("Chrome cache", "Chrome", "chrome", BrowserFolders(@"Google\Chrome\User Data")),
                () => CleanApp("Edge cache", "Edge", "msedge", BrowserFolders(@"Microsoft\Edge\User Data")),
                () => CleanApp("VS Code cache", "VS Code", "Code", CodeFolders()),
                // Not pip\cache\wheels: those were built on this machine and can be slow to rebuild.
                () => CleanOld("Python downloads (pip)", PackageAge,
                    Path.Combine(places.Local, @"pip\cache\http"), Path.Combine(places.Local, @"pip\cache\http-v2")),
                // Only _cacache. _npx next to it holds tools that may be running right now.
                () => CleanOld("Node downloads (npm)", PackageAge, Path.Combine(places.Local, @"npm-cache\_cacache")),
                () => CleanOld("Crash reports", DumpAge, Path.Combine(places.Local, "CrashDumps")),
                () => CleanTemp()
            };
            var results = new Result[jobs.Count];
            Parallel.For(0, jobs.Count, new ParallelOptions { MaxDegreeOfParallelism = 4 },
                i => { results[i] = jobs[i](); });
            return results.ToList();
        }

        // ---- what to clean -------------------------------------------------------------------

        List<string> BrowserFolders(string userData)
        {
            var folders = new List<string>();
            string root = Path.Combine(places.Local, userData);
            if (!Directory.Exists(root)) return folders;
            foreach (string name in BrowserSharedCaches) folders.Add(Path.Combine(root, name));
            foreach (string profile in Directory.GetDirectories(root))
            {
                if (!File.Exists(Path.Combine(profile, "Preferences"))) continue;
                foreach (string name in BrowserProfileCaches) folders.Add(Path.Combine(profile, name));
            }
            return folders;
        }

        List<string> CodeFolders()
        {
            string root = Path.Combine(places.Roaming, "Code");
            return new[] { "Cache", "CachedData", "CachedExtensionVSIXs", "Code Cache", "GPUCache" }
                .Select(n => Path.Combine(root, n)).ToList();
        }

        // ---- how to clean --------------------------------------------------------------------

        Result CleanApp(string name, string label, string process, List<string> folders)
        {
            var r = new Result { Name = name };
            r.State = check(process);
            bool clear = r.State == AppState.Closed || (dryRun && r.State == AppState.Background);
            if (r.State == AppState.Background && !dryRun && folders.Any(f => Walk(f).Any()))
            {
                clear = closeBackground(process);
                if (clear) r.ClosedApp = label;
            }
            if (!clear)
            {
                foreach (string f in folders)
                    foreach (FileInfo file in Walk(f)) r.Kept += file.Length;
                if (r.Kept > 0) r.OpenApp = label;
                return r;
            }
            foreach (string f in folders) EmptyFolder(f, TimeSpan.Zero, r);
            return r;
        }

        Result CleanOld(string name, TimeSpan age, params string[] folders)
        {
            var r = new Result { Name = name };
            foreach (string f in folders) EmptyFolder(f, age, r);
            return r;
        }

        // Deletes the files inside a folder, then the subfolders that ended up empty. Keeps the folder.
        void EmptyFolder(string folder, TimeSpan age, Result r)
        {
            DateTime cutoff = DateTime.UtcNow - age;
            foreach (FileInfo file in Walk(folder))
                if (age == TimeSpan.Zero || Stamp(file) < cutoff) DeleteFile(file, r);
            if (!dryRun) RemoveEmptyFolders(folder);
        }

        Result CleanTemp()
        {
            var r = new Result { Name = "Temporary files" };
            var root = new DirectoryInfo(places.Temp);
            if (!root.Exists || IsLink(root)) return r;
            DateTime cutoff = DateTime.UtcNow - TempAge;

            foreach (FileSystemInfo entry in root.GetFileSystemInfos())
            {
                if (TempKeep.Contains(entry.Name, StringComparer.OrdinalIgnoreCase) || IsLink(entry)) continue;
                try
                {
                    var file = entry as FileInfo;
                    if (file != null)
                    {
                        if (Stamp(file) < cutoff && !Documents.Contains(file.Extension)) DeleteFile(file, r);
                    }
                    else CleanTempFolder((DirectoryInfo)entry, cutoff, r);
                }
                catch (IOException) { r.Busy++; }
                catch (UnauthorizedAccessException) { r.Busy++; }
            }
            return r;
        }

        // A Temp folder goes as a whole or not at all, so a running program never loses half its files.
        void CleanTempFolder(DirectoryInfo dir, DateTime cutoff, Result r)
        {
            bool resuming = dir.Name.EndsWith(DeletingSuffix, StringComparison.Ordinal);
            var files = new List<FileInfo>();
            if (!resuming)
            {
                bool disposable = TempDisposable.Any(
                    p => dir.Name.StartsWith(p, StringComparison.OrdinalIgnoreCase));
                if (!CollectIfStale(dir, cutoff, disposable, files)) return;
                if (files.Any(f => Binaries.Contains(f.Extension) && InUse(f))) { r.Busy++; return; }
            }
            else files.AddRange(Walk(dir.FullName));

            if (dryRun) { r.Freed += files.Sum(f => f.Length); r.Files += files.Count; return; }

            // Windows refuses to rename a folder while any file inside it is open: a free safety check.
            if (!resuming) dir.MoveTo(dir.FullName + DeletingSuffix);
            DeleteTree(dir, r);
        }

        // False when anything inside is recent, unreadable, a git repo, or looks like a document.
        static bool CollectIfStale(DirectoryInfo dir, DateTime cutoff, bool disposable, List<FileInfo> files)
        {
            if (Stamp(dir) >= cutoff) return false;
            foreach (FileSystemInfo e in dir.GetFileSystemInfos())
            {
                if (e.Name.Equals(".git", StringComparison.OrdinalIgnoreCase)) return false;
                if (IsLink(e)) continue;
                var sub = e as DirectoryInfo;
                if (sub != null)
                {
                    if (!CollectIfStale(sub, cutoff, disposable, files)) return false;
                    continue;
                }
                if (Stamp(e) >= cutoff) return false;
                if (!disposable && Documents.Contains(e.Extension)) return false;
                files.Add((FileInfo)e);
            }
            return true;
        }

        // ---- file helpers --------------------------------------------------------------------

        // Every file under a folder. Never steps through a link or junction, so it cannot leave the folder.
        static IEnumerable<FileInfo> Walk(string folder)
        {
            var pending = new Stack<DirectoryInfo>();
            var root = new DirectoryInfo(folder);
            if (root.Exists && !IsLink(root)) pending.Push(root);
            while (pending.Count > 0)
            {
                FileSystemInfo[] entries;
                try { entries = pending.Pop().GetFileSystemInfos(); }
                catch (IOException) { continue; }
                catch (UnauthorizedAccessException) { continue; }
                foreach (FileSystemInfo e in entries)
                {
                    if (IsLink(e)) continue;
                    var d = e as DirectoryInfo;
                    if (d != null) pending.Push(d);
                    else yield return (FileInfo)e;
                }
            }
        }

        void DeleteFile(FileInfo file, Result r)
        {
            try
            {
                long size = file.Length;
                if (!dryRun)
                {
                    if (file.IsReadOnly) file.IsReadOnly = false;
                    file.Delete();
                }
                r.Freed += size;
                r.Files++;
            }
            catch (IOException) { r.Busy++; }
            catch (UnauthorizedAccessException) { r.Busy++; }
        }

        void DeleteTree(DirectoryInfo dir, Result r)
        {
            foreach (FileSystemInfo e in dir.GetFileSystemInfos())
            {
                var sub = e as DirectoryInfo;
                if (sub == null) DeleteFile((FileInfo)e, r);
                else if (IsLink(sub)) Directory.Delete(sub.FullName, false); // the link only, not its target
                else DeleteTree(sub, r);
            }
            try { Directory.Delete(dir.FullName, false); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        static void RemoveEmptyFolders(string folder)
        {
            var root = new DirectoryInfo(folder);
            if (!root.Exists || IsLink(root)) return;
            try
            {
                foreach (DirectoryInfo sub in root.GetDirectories())
                {
                    if (IsLink(sub)) continue;
                    RemoveEmptyFolders(sub.FullName);
                    try { Directory.Delete(sub.FullName, false); } // refuses unless empty
                    catch (IOException) { }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // The later of created and modified: an unzipped file keeps its old "modified" date.
        static DateTime Stamp(FileSystemInfo e)
        {
            return e.CreationTimeUtc > e.LastWriteTimeUtc ? e.CreationTimeUtc : e.LastWriteTimeUtc;
        }

        static bool IsLink(FileSystemInfo e)
        {
            return (e.Attributes & FileAttributes.ReparsePoint) != 0;
        }

        // A loaded program or library cannot be opened for writing.
        static bool InUse(FileInfo file)
        {
            if (file.IsReadOnly) return false;
            try { using (file.Open(FileMode.Open, FileAccess.ReadWrite, FileShare.None)) return false; }
            catch (IOException) { return true; }
            catch (UnauthorizedAccessException) { return true; }
        }
    }
}
