// Brings in levels, skaters, parks and tricks from folders and archives. Finding them only reads (archives
// are unpacked to a temporary folder); Copy adds files to the game's folders and never replaces one.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

// A task running in the background: what it is doing, and whether to stop
public class Job
{
    public volatile string Text = "";
    public volatile bool Cancel;
    public void Step(string text) { Text = text; Check(); }
    public void Check() { if (Cancel) throw new OperationCanceledException(); }
}

public enum State { New, Repair, Incomplete, Have, Different, Clash }

public class Found
{
    public Item Item;
    public string From;                 // the folder or archive it was in
    public State State;
    public bool Want;
    public List<Move> Own = new List<Move>();           // its own data, to the game's Data folder
    public List<Move> Shared = new List<Move>();        // sounds, models and the like that came with it
    public bool CanImport { get { return State == State.New || State == State.Repair || State == State.Incomplete; } }
    public string Status
    {
        get
        {
            switch (State)
            {
                case State.New: return "New";
                case State.Repair: return "Adds files yours is missing";
                case State.Incomplete: return "Files missing";
                case State.Have: return "Already have it";
                case State.Different: return "Different from yours, skipped";
                default: return Item.Kind == Kind.Level ? "Clashes with another level" : "Same name as another here";
            }
        }
    }
}

// What an import added, so that it can be taken away again
public class Added
{
    public readonly List<FileInfo> Files = new List<FileInfo>();
    public readonly List<string> Folders = new List<string>();

    // Returns how many files were left because they have changed since.
    public int Remove()
    {
        int kept = 0;
        foreach (var was in Files)
            try
            {
                var now = new FileInfo(was.FullName);
                if (!now.Exists) continue;
                if (now.Length != was.Length || now.LastWriteTimeUtc != was.LastWriteTimeUtc) { kept++; continue; }
                now.Delete();
            }
            catch (Exception) { kept++; }
        foreach (var d in Enumerable.Reverse(Folders))
            try { Directory.Delete(d); } catch (Exception) { }      // only works on an empty folder
        return kept;
    }
}

public class Importer : IDisposable
{
    public readonly List<string> Notes = new List<string>();        // what couldn't be read or used
    readonly Job job;
    readonly LevelStore levels;
    readonly SaveStore saves;
    readonly string data, temp;
    readonly List<Source> sources = new List<Source>();
    int unpacked, oddSaves;

    class Source
    {
        public string Name;
        public List<string> Files = new List<string>();
        public HashSet<string> Only;    // when single level files were picked, the ones that count
    }

    static readonly string[] ArchiveTypes = { ".zip", ".rar", ".7z" };
    static readonly Dictionary<string, long> SaveSizes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase)
        { { ".ska", 90112 }, { ".prk", 35840 }, { ".cat", 34816 } };       // THUG Pro always writes these sizes
    // The kinds of file levels are made of. Anything else in a download stays where it is.
    static readonly HashSet<string> DataTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { ".prx", ".xbx", ".qb", ".snd", ".pcm", ".wav", ".img", ".bik", ".ska", ".col", ".tex", ".scn", ".mdl", ".skin", ".cas" };

    public Importer(string game, Job job)
    {
        this.job = job;
        levels = new LevelStore(Path.Combine(game, "User"));
        saves = new SaveStore(Path.Combine(game, "Save"), Kind.Skater, Kind.Park, Kind.Trick);
        data = Path.Combine(levels.Root, "Data");
        temp = Path.Combine(Path.GetTempPath(), "TPCM-" + Guid.NewGuid().ToString("N").Substring(0, 8));
    }

    public void Dispose()
    {
        if (!Directory.Exists(temp)) return;
        try
        {
            foreach (var f in Directory.GetFiles(temp, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
            Directory.Delete(temp, true);
        }
        catch (Exception) { }
    }

    // ---- reading what was picked ----

    static bool IsLevelFile(string f) { return Regex.IsMatch(f, @"\.level\.(json|dat)$", RegexOptions.IgnoreCase); }
    static bool IsArchive(string f) { return ArchiveTypes.Contains(Path.GetExtension(f).ToLowerInvariant()); }
    static bool IsSave(string f) { return SaveSizes.ContainsKey(Path.GetExtension(f)); }
    static bool Useful(string f) { return IsLevelFile(f) || IsSave(f) || IsArchive(f) || DataTypes.Contains(Path.GetExtension(f)); }

    public List<Found> Find(IEnumerable<string> picked)
    {
        var single = new List<string>();
        foreach (var p in picked.Select(x => Path.GetFullPath(x)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            job.Step("Looking in " + Path.GetFileName(p));
            if (Directory.Exists(p)) TakeFolder(p, Path.GetFileName(p.TrimEnd('\\')), 0);
            else if (IsArchive(p)) TakeArchive(p, Path.GetFileName(p), 0);
            else single.Add(p);
        }
        // A level picked by its .level file: its data is next to it, or in the Data folder there.
        foreach (var g in single.Where(IsLevelFile).GroupBy(f => Path.GetDirectoryName(f), StringComparer.OrdinalIgnoreCase))
        {
            var s = new Source { Name = Path.GetFileName(g.Key), Only = new HashSet<string>(g.Select(LevelId), StringComparer.OrdinalIgnoreCase) };
            s.Files.AddRange(Directory.GetFiles(g.Key).Where(f => !IsSave(f)));
            Walk(Path.Combine(g.Key, "Data"), s.Files, 0);
            sources.Add(s);
        }
        foreach (var f in single.Where(IsSave))
            sources.Add(new Source { Name = Path.GetFileName(Path.GetDirectoryName(f)), Files = { f } });

        job.Step("Comparing with what you have");
        var found = FindLevels();
        found.AddRange(FindSaves());
        if (oddSaves > 0) Notes.Add(oddSaves + (oddSaves == 1 ? " file" : " files") + " with a skater, park or trick ending didn't have the right size and " +
            (oddSaves == 1 ? "was" : "were") + " left out.");
        return found.OrderBy(f => f.Item.Kind).ThenBy(f => f.Item.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    void TakeFolder(string dir, string name, int depth)
    {
        var s = new Source { Name = name };
        Walk(dir, s.Files, 0);
        sources.Add(s);
        if (depth < 3)
            foreach (var f in s.Files.Where(IsArchive).ToList()) TakeArchive(f, name + " > " + Path.GetFileName(f), depth + 1);
    }

    void Walk(string dir, List<string> files, int depth)
    {
        if (depth > 25 || !Directory.Exists(dir)) return;
        job.Check();
        try
        {
            files.AddRange(Directory.GetFiles(dir).Where(Useful));
            foreach (var d in Directory.GetDirectories(dir)) Walk(d, files, depth + 1);
        }
        catch (UnauthorizedAccessException) { }     // not the user's to read
        catch (PathTooLongException) { Notes.Add("Some folder names in " + dir + " are too long to read."); }
    }

    void TakeArchive(string file, string name, int depth)
    {
        job.Step("Unpacking " + Path.GetFileName(file));
        string to = Path.Combine(temp, (++unpacked).ToString());
        try
        {
            bool any;
            try { any = Path.GetExtension(file).Equals(".zip", StringComparison.OrdinalIgnoreCase) ? Unzip(file, to) : Untar(file, to); }
            catch (InvalidDataException) { any = Untar(file, to); }     // a kind of zip .NET can't read
            if (any) TakeFolder(to, name, depth);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception e)
        {
            Notes.Add(name + " couldn't be opened (" + e.Message.Trim() + "). Extract it yourself, then import the folder.");
        }
    }

    static bool WorthOpening(IEnumerable<string> names) { return names.Any(n => IsLevelFile(n) || IsSave(n) || IsArchive(n)); }

    bool Unzip(string file, string to)
    {
        using (var z = ZipFile.OpenRead(file))
        {
            var want = z.Entries.Where(e => e.Name != "" && Useful(e.Name)).ToList();
            if (!WorthOpening(want.Select(e => e.Name))) return false;
            Directory.CreateDirectory(to);
            if (want.Sum(e => e.Length) > new DriveInfo(Path.GetPathRoot(to)).AvailableFreeSpace) throw new IOException("there isn't enough free space to unpack it");
            foreach (var e in want)
            {
                job.Check();
                var parts = e.FullName.Replace('/', '\\').Split('\\').Where(x => x != "").ToArray();
                if (parts.Any(x => x.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || x.Trim('.', ' ') == "")) continue;
                string path = Path.GetFullPath(Path.Combine(to, string.Join("\\", parts)));
                if (!path.StartsWith(to + "\\", StringComparison.OrdinalIgnoreCase) || File.Exists(path)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                e.ExtractToFile(path);
            }
        }
        return true;
    }

    // Windows comes with a tar that also reads .rar and .7z. By itself it refuses paths that lead outside the target.
    bool Untar(string file, string to)
    {
        var names = new List<string>();
        Tar("-tf \"" + file + "\"", names);
        if (!WorthOpening(names)) return false;
        Directory.CreateDirectory(to);
        Tar("-xf \"" + file + "\" -C \"" + to + "\"", null);
        return true;
    }

    void Tar(string args, List<string> output)
    {
        string exe = Path.Combine(Environment.SystemDirectory, "tar.exe");
        if (!File.Exists(exe)) throw new IOException("this version of Windows can't open it");
        var error = new List<string>();
        using (var p = new Process { StartInfo = new ProcessStartInfo(exe, args)
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true } })
        {
            p.OutputDataReceived += (s, e) => { if (e.Data != null && output != null) output.Add(e.Data); };
            p.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (error) error.Add(e.Data); };
            p.Start();
            p.StandardInput.Close();        // so a password question fails instead of waiting
            p.BeginOutputReadLine(); p.BeginErrorReadLine();
            while (!p.WaitForExit(200))
                if (job.Cancel) { try { p.Kill(); } catch (Exception) { } p.WaitForExit(); job.Check(); }
            p.WaitForExit();                // the last of the output
            if (p.ExitCode != 0) throw new IOException(error.Count > 0 ? error[0].Replace("tar.exe: ", "") : "it may be damaged");
        }
    }

    // ---- working out what each thing is made of ----

    static string LevelId(string f) { return Regex.Match(Path.GetFileName(f), @"^(.+)\.level\.", RegexOptions.IgnoreCase).Groups[1].Value; }

    static bool Inside(string path, string dir) { return path.StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase); }

    // How many leading folders two paths share: the most is the nearest
    static int Common(string a, string b)
    {
        string[] x = a.Split('\\'), y = b.Split('\\');
        int n = 0;
        while (n < x.Length && n < y.Length && x[n].Equals(y[n], StringComparison.OrdinalIgnoreCase)) n++;
        return n;
    }

    bool Same(string a, string b)
    {
        job.Check();
        if (new FileInfo(a).Length != new FileInfo(b).Length) return false;
        byte[] x = new byte[1 << 16], y = new byte[1 << 16];
        using (var f = File.OpenRead(a))
        using (var g = File.OpenRead(b))
            for (;;)
            {
                int n = f.Read(x, 0, x.Length), m = 0;
                while (m < n) { int k = g.Read(y, m, n - m); if (k == 0) return false; m += k; }
                if (n == 0) return true;
                for (int i = 0; i < n; i++) if (x[i] != y[i]) return false;
            }
    }

    List<Found> FindLevels()
    {
        var mine = new Dictionary<string, Item>(StringComparer.OrdinalIgnoreCase);
        foreach (var l in levels.Scan()) mine[l.Id] = l;
        var claimed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);     // target -> file from this import
        var seen = new Dictionary<string, Found>(StringComparer.OrdinalIgnoreCase);
        var all = new List<Found>();

        foreach (var src in sources)
        {
            if (!src.Files.Any(IsLevelFile)) continue;
            var byName = src.Files.ToLookup(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase);
            var dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in src.Files)
                for (string d = Path.GetDirectoryName(f); d != null && dirs.Add(d); d = Path.GetDirectoryName(d)) { }
            var dataDirs = dirs.Where(d => Path.GetFileName(d).Equals("Data", StringComparison.OrdinalIgnoreCase)).ToList();
            var looseDirs = dirs.Where(d => Path.GetFileName(Path.GetDirectoryName(d) ?? "").Equals("Levels", StringComparison.OrdinalIgnoreCase))
                                .ToLookup(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase);
            var sharedOf = new Dictionary<string, List<Move>>(StringComparer.OrdinalIgnoreCase);

            foreach (var g in src.Files.Where(IsLevelFile).GroupBy(f => Path.Combine(Path.GetDirectoryName(f), LevelId(f)), StringComparer.OrdinalIgnoreCase))
            {
                string id = LevelId(g.First()), dir = Path.GetDirectoryName(g.First());
                if (src.Only != null && !src.Only.Contains(id)) continue;
                job.Step("Checking " + id);
                var it = new Item { Kind = Kind.Level, Id = id, Folder = "", Files = g.ToList() };
                LevelStore.Read(it);
                var found = new Found { Item = it, From = src.Name };

                foreach (var a in it.Archives.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    string f = byName[a].OrderByDescending(x => Common(x, dir)).FirstOrDefault();
                    if (f != null) found.Own.Add(new Move { From = f, To = Path.Combine(data, "Pre", a) });
                    else if (!levels.HasArchive(a)) it.Missing.Add(a);
                }
                bool loose = false;
                foreach (var name in LevelStore.LooseFolders(it))
                {
                    string d = looseDirs[name].OrderByDescending(x => Common(x, dir)).FirstOrDefault();
                    if (d == null) continue;
                    var files = src.Files.Where(f => Inside(f, d) && DataTypes.Contains(Path.GetExtension(f)))
                        .Select(f => new Move { From = f, To = Path.Combine(data, "Levels", name, f.Substring(d.Length + 1)) }).ToList();
                    if (name.Equals(it.Scene, StringComparison.OrdinalIgnoreCase) && files.Count > 0) loose = true;
                    // with archives, the loose files are leftovers from making the level: not worth a clash
                    (it.Archives.Length == 0 ? found.Own : found.Shared).AddRange(files);
                }
                if (it.Archives.Length == 0 && !loose && !levels.HasLoose(it.Scene)) it.Missing.Add("Levels\\" + it.Scene);

                // sounds, models and so on from the Data folder that goes with it, which can't be matched to one level
                string root = dataDirs.Where(d => { string p = Path.GetDirectoryName(d); return p != null && (dir.Equals(p, StringComparison.OrdinalIgnoreCase) || Inside(dir, p)); })
                                      .OrderByDescending(d => d.Length).FirstOrDefault();
                if (root != null)
                {
                    List<Move> shared;
                    if (!sharedOf.TryGetValue(root, out shared))
                        sharedOf[root] = shared = src.Files.Where(f => Inside(f, root) && DataTypes.Contains(Path.GetExtension(f)))
                            .Select(f => new Move { From = f, To = Path.Combine(data, f.Substring(root.Length + 1)) })
                            .Where(m => SharedKind(root, m.From, dirs)).ToList();
                    found.Shared.AddRange(shared);
                }

                bool clash = found.Own.Any(m => { string c; return (File.Exists(m.To) && !Same(m.From, m.To)) || (claimed.TryGetValue(m.To, out c) && !Same(m.From, c)); });
                Item have; Found twin;
                if (seen.TryGetValue(id, out twin))
                {
                    if (!clash && SameInfo(it, twin.Item)) continue;    // the same level again, for example from a backup
                    found.State = State.Clash;
                }
                else if (mine.TryGetValue(id, out have))
                    found.State = clash || !SameInfo(it, have) ? State.Different
                        : have.Missing.Any(x => found.Own.Any(m => m.To.EndsWith("\\" + x, StringComparison.OrdinalIgnoreCase) || m.To.IndexOf("\\" + x + "\\", StringComparison.OrdinalIgnoreCase) > 0)) ? State.Repair
                        : State.Have;
                else found.State = clash ? State.Clash : it.Missing.Count > 0 ? State.Incomplete : State.New;
                if (twin == null) seen[id] = found;
                found.Want = found.State == State.New || found.State == State.Repair;
                if (found.CanImport) foreach (var m in found.Own) claimed[m.To] = m.From;
                all.Add(found);
            }
        }
        return all;
    }

    static bool SharedKind(string root, string file, HashSet<string> dirs)
    {
        var rel = file.Substring(root.Length + 1).Split('\\');
        if (rel.Length < 2 || new[] { "pre", "levels", "music" }.Contains(rel[0].ToLowerInvariant())) return false;
        return !dirs.Contains(Path.Combine(root, rel[0], "Pre"));       // a folder of parked level data
    }

    // The game makes the .dat from the .json, so the .json decides when both sides have one.
    bool SameInfo(Item a, Item b)
    {
        foreach (var ext in new[] { ".json", ".dat" })
        {
            string x = a.Files.FirstOrDefault(f => f.EndsWith(ext, StringComparison.OrdinalIgnoreCase)),
                   y = b.Files.FirstOrDefault(f => f.EndsWith(ext, StringComparison.OrdinalIgnoreCase));
            if (x != null && y != null) return Same(x, y);
        }
        return true;        // nothing to compare but the archives
    }

    List<Found> FindSaves()
    {
        var mine = saves.Scan().ToLookup(l => l.Id, StringComparer.OrdinalIgnoreCase);
        var all = new List<Found>();
        var files = sources.SelectMany(s => s.Files.Where(f => IsSave(f) && !IsData(f)).Select(f => new { File = f, From = s.Name }))
                           .GroupBy(x => x.File, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
                           .OrderByDescending(x => File.GetLastWriteTimeUtc(x.File)).ToList();     // of two with one name, offer the newest
        foreach (var x in files)
        {
            job.Check();
            string ext = Path.GetExtension(x.File);
            if (new FileInfo(x.File).Length != SaveSizes[ext]) { oddSaves++; continue; }
            var found = new Found { Item = SaveStore.Read(x.File, ""), From = x.From };
            var twins = all.Where(f => f.Item.Id.Equals(found.Item.Id, StringComparison.OrdinalIgnoreCase)).ToList();
            var have = mine[found.Item.Id].ToList();
            if (twins.Any(t => Same(t.Item.Files[0], x.File))) continue;
            found.State = have.Any(h => Same(h.Files[0], x.File)) ? State.Have : have.Count > 0 ? State.Different : twins.Count > 0 ? State.Clash : State.New;
            found.Want = found.State == State.New;
            all.Add(found);
        }
        return all;
    }

    // The game's animations also end in .ska
    static bool IsData(string f) { return f.IndexOf("\\Data\\", StringComparison.OrdinalIgnoreCase) >= 0; }

    // ---- adding ----

    public Added Copy(List<Found> chosen, string folder)
    {
        string toLevels = levels.SubFolder(folder), toSaves = saves.SubFolder(folder);
        var plan = new List<Move>();
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Action<Move, bool> add = (m, must) =>
        {
            if (taken.Contains(m.To) || (!must && File.Exists(m.To))) return;
            taken.Add(m.To); plan.Add(m);
        };
        foreach (var f in chosen.Where(f => f.CanImport)) foreach (var m in f.Own) add(m, false);
        foreach (var f in chosen.Where(f => f.CanImport)) foreach (var m in f.Shared) add(m, false);
        foreach (var f in chosen.Where(f => f.CanImport && f.State != State.Repair))
            foreach (var x in f.Item.Files) add(new Move { From = x, To = Path.Combine(f.Item.Kind == Kind.Level ? toLevels : toSaves, Path.GetFileName(x)) }, true);

        if (plan.Sum(m => new FileInfo(m.From).Length) > new DriveInfo(Path.GetPathRoot(levels.Root)).AvailableFreeSpace)
            throw new ManagerError("There isn't enough free space on the drive THUG Pro is on.");
        var added = new Added();
        try
        {
            for (int i = 0; i < plan.Count; i++)
            {
                job.Step("Copying " + (i + 1) + " of " + plan.Count + ": " + Path.GetFileName(plan[i].To));
                var need = new Stack<string>();
                for (string d = Path.GetDirectoryName(plan[i].To); !Directory.Exists(d); d = Path.GetDirectoryName(d)) need.Push(d);
                foreach (var d in need) { Directory.CreateDirectory(d); added.Folders.Add(d); }
                bool ours = !File.Exists(plan[i].To);
                try { File.Copy(plan[i].From, plan[i].To, false); }
                catch (Exception) { if (ours) try { File.Delete(plan[i].To); } catch (Exception) { } throw; }     // half a file
                File.SetAttributes(plan[i].To, FileAttributes.Normal);
                var info = new FileInfo(plan[i].To); info.Refresh();
                long read = info.Length;        // FileInfo remembers what it read, for Undo
                added.Files.Add(info);
            }
        }
        catch (Exception e)
        {
            added.Remove();
            if (e is OperationCanceledException) throw;
            throw new ManagerError("A file couldn't be copied:\n" + e.Message + "\n\nNothing was imported.");
        }
        return added;
    }
}
