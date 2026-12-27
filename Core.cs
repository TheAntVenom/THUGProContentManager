// Finds THUG Pro's imported levels, created skaters, parks and tricks, and moves them in and out of the
// folders the game reads. An item is "active" when its files are directly in that folder and "inactive"
// when they are in a sub-folder, where the game doesn't look. Nothing here overwrites a file, and deleting
// sends files to the Recycle Bin.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

public class ManagerError : Exception { public ManagerError(string m) : base(m) { } }

// Where THUG Pro is. It keeps User and Save next to THUGPro.exe, wherever that is.
public static class Install
{
    public static readonly string Usual = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "THUG Pro");

    // User is enough, for those who renamed the .exe
    public static bool Valid(string dir) { return File.Exists(Path.Combine(dir, "THUGPro.exe")) || Directory.Exists(Path.Combine(dir, "User")); }

    // Windows protects some folders, such as Program Files.
    public static bool CanWrite(string dir)
    {
        foreach (var d in new[] { dir, Path.Combine(dir, "User"), Path.Combine(dir, "Save") }.Where(Directory.Exists))
            try { using (File.Create(Path.Combine(d, "TPCM-" + Guid.NewGuid().ToString("N") + ".tmp"), 1, FileOptions.DeleteOnClose)) { } }
            catch (Exception) { return false; }
        return true;
    }
}

public enum Kind { Level, Skater, Park, Trick }

public class Item
{
    public Kind Kind;
    public string Id;                   // what its files are called; two active items can't share one
    public string Folder;               // sub-folder it is in, "" when active
    public string Name;                 // as the game lists it
    public List<string> Files = new List<string>();     // the files that make the game list it, full paths
    public List<string> Missing = new List<string>();
    public bool Want;                   // the tick
    public bool Active { get { return Folder == ""; } }
    public string Key { get { return (Folder + "\\" + Id).ToLowerInvariant(); } }

    public string Creator = "";         // levels only, down to Archives
    public string Scene, Sky;
    public string[] Archives;           // .prx names; empty when the level uses loose files
    public DateTime Saved;              // skaters, parks and tricks only
}

public class Move { public string From, To; }

// What deleting some items takes away: the files that put them on the game's list, and data only they use
public class Removal { public List<Item> Items; public List<string> Listed, Data; }

// A folder the game reads, with the sub-folders that hold what is turned off.
public abstract class Store
{
    public readonly string Root;
    public const string DefaultFolder = "Disabled";

    protected Store(string root) { Root = Path.GetFullPath(root).TrimEnd('\\'); }

    public abstract List<Item> Scan();
    protected abstract void CheckLimits(List<Item> items);
    protected virtual void PlanData(List<Item> on, Mover mover) { }
    protected virtual IEnumerable<string> OwnData(List<Item> gone, List<Item> rest) { return new string[0]; }
    protected virtual bool OffLimits(string topFolder) { return false; }

    public void MakeDefaultFolder()
    {
        if (Directory.Exists(Root)) Directory.CreateDirectory(Path.Combine(Root, DefaultFolder));
    }

    // Root itself, then every sub-folder that can hold inactive items
    protected IEnumerable<string> Folders()
    {
        if (!Directory.Exists(Root)) yield break;
        yield return Root;
        foreach (var d in Directory.GetDirectories(Root))
            if (!OffLimits(Path.GetFileName(d)))
            {
                yield return d;
                foreach (var s in Directory.GetDirectories(d, "*", SearchOption.AllDirectories)) yield return s;
            }
    }

    protected string Short(string dir) { return dir.Length == Root.Length ? "" : dir.Substring(Root.Length + 1); }

    public string[] FolderNames() { return Folders().Skip(1).Select(Short).OrderBy(f => f, StringComparer.CurrentCultureIgnoreCase).ToArray(); }

    // These names come from files made by other people and become paths, so they must be plain names.
    protected static string SafeName(string s)
    {
        if (string.IsNullOrWhiteSpace(s) || s.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || s.Trim('.', ' ') == "") return null;
        return s;
    }

    // The full path of a sub-folder the user named
    public string SubFolder(string name) { return Path.Combine(Root, CheckFolderName(name)); }

    string CheckFolderName(string name)
    {
        name = (name ?? "").Trim();
        if (name == "") throw new ManagerError("Pick or type a folder for what you unticked.");
        foreach (var part in name.Split('\\'))
            if (SafeName(part) == null || part != part.Trim() || part.EndsWith(".") ||
                Regex.IsMatch(part, @"^(con|prn|aux|nul|com\d|lpt\d)(\..*)?$", RegexOptions.IgnoreCase))
                throw new ManagerError("\"" + name + "\" can't be used as a folder name.");
        if (OffLimits(name.Split('\\')[0]))
            throw new ManagerError(name.Split('\\')[0] + " is the game's own folder. Pick another name.");
        return name;
    }

    // Collects moves, checking each against the disk as it will be once the earlier ones are done.
    protected class Mover
    {
        public readonly List<Move> Moves = new List<Move>();
        readonly HashSet<string> taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            freed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // With no clash message, a target that is already there is left alone.
        public void Add(string from, string to, string clash)
        {
            if (freed.Contains(from)) return;
            if ((File.Exists(to) && !freed.Contains(to)) || taken.Contains(to))
            {
                if (clash == null) return;
                throw new ManagerError(clash);
            }
            Moves.Add(new Move { From = from, To = to });
            taken.Add(to); freed.Add(from);
        }

        public void AddTree(string from, string to)
        {
            if (!Directory.Exists(from)) return;
            foreach (var f in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
                Add(f, Path.Combine(to, f.Substring(from.Length + 1)), null);
        }
    }

    // Works out every move for the ticks as they are, and refuses before anything has moved.
    public List<Move> Plan(List<Item> items, string folder)
    {
        var off = items.Where(l => l.Active && !l.Want).ToList();
        var on = items.Where(l => !l.Active && l.Want).ToList();
        CheckLimits(items);
        var mover = new Mover();
        if (off.Count > 0)
        {
            folder = CheckFolderName(folder);
            foreach (var l in off)
                foreach (var f in l.Files)
                    mover.Add(f, Path.Combine(Root, folder, Path.GetFileName(f)), "\"" + folder + "\" already has a file named " +
                        Path.GetFileName(f) + ". Pick another folder for what you unticked.");
        }
        PlanData(on, mover);
        // the items' own files last, so the game never lists a level whose data isn't there yet
        foreach (var l in on)
        {
            if (items.Any(o => o != l && o.Want && o.Id.Equals(l.Id, StringComparison.OrdinalIgnoreCase)))
                throw new ManagerError("Two ticked items have the file name " + l.Id + ". Untick one of them.");
            foreach (var f in l.Files)
                mover.Add(f, Path.Combine(Root, Path.GetFileName(f)), Path.GetFileName(f) + " is already active.");
        }
        return mover.Moves;
    }

    // Going over a limit is refused only when it is this change that turns something of that kind on.
    protected static void CheckLimit(List<Item> items, Kind kind, int limit, string what)
    {
        int n = items.Count(l => l.Kind == kind && l.Want);
        if (n > limit && items.Any(l => l.Kind == kind && l.Want && !l.Active))
            throw new ManagerError(n + " " + what + " are ticked, but the game only shows " + limit + ". Untick " + (n - limit) + " more.");
    }

    // Does all the moves, or puts everything back and throws.
    public static void Run(List<Move> moves)
    {
        foreach (var m in moves)
            if (!File.Exists(m.From)) throw new ManagerError(Path.GetFileName(m.From) + " is no longer where it was. Nothing was moved.");
        var done = new List<Move>();
        try
        {
            foreach (var m in moves)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(m.To));
                File.Move(m.From, m.To);        // fails if the target exists
                done.Add(m);
            }
        }
        catch (Exception e)
        {
            var stuck = new List<string>();
            done.Reverse();
            foreach (var m in done)
                try { File.Move(m.To, m.From); }
                catch (Exception) { stuck.Add(m.To); }
            throw new ManagerError("Windows wouldn't move a file:\n" + e.Message + "\n\n" + (stuck.Count == 0
                ? "Everything was put back as it was."
                : "These couldn't be put back and are still here:\n" + string.Join("\n", stuck.Take(10))));
        }
    }

    public static List<Move> Reverse(List<Move> moves)
    {
        return Enumerable.Reverse(moves).Select(m => new Move { From = m.To, To = m.From }).ToList();
    }

    // Looks at the disk again, so that data another level needs by now is never on the list.
    public Removal PlanDelete(IEnumerable<string> keys)
    {
        var wanted = new HashSet<string>(keys);
        var all = Scan();
        var gone = all.Where(l => wanted.Contains(l.Key)).ToList();
        if (gone.Count != wanted.Count) throw new ManagerError("Some of these files have changed or moved. Nothing was deleted. Select them again.");
        return new Removal
        {
            Items = gone, Listed = gone.SelectMany(l => l.Files).ToList(),
            Data = OwnData(gone, all.Where(l => !wanted.Contains(l.Key)).ToList()).ToList()
        };
    }

    public static void Delete(Removal r, IntPtr window)
    {
        foreach (var f in r.Listed.Concat(r.Data).SelectMany(p => Directory.Exists(p) ? Directory.GetFiles(p, "*", SearchOption.AllDirectories) : new[] { p }))
            try { File.Open(f, FileMode.Open, FileAccess.Read, FileShare.None).Close(); }
            catch (Exception e) { throw new ManagerError("A file can't be deleted right now:\n" + e.Message + "\n\nNothing was deleted."); }
        // the listing first, so the game never lists a level whose data is gone
        Recycle(r.Listed, window);
        Recycle(r.Data, window);
    }

    public static void Recycle(List<string> paths, IntPtr window)
    {
        if (paths.Count == 0) return;
        var op = new FileOp { Window = window, Func = 3, From = string.Join("\0", paths) + "\0\0",
            Flags = 0x40 | 0x10 | 0x4000 };      // to the Recycle Bin, without asking again, but ask if something won't fit in it
        SHFileOperation(ref op);
        var left = paths.Where(p => File.Exists(p) || Directory.Exists(p)).ToList();
        if (left.Count > 0) throw new ManagerError("These weren't deleted and are still here:\n\n" + string.Join("\n", left.Take(10)) +
            (left.Count > 10 ? "\nand " + (left.Count - 10) + " more" : "") + "\n\nAnything that was deleted is in the Recycle Bin.");
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct FileOp { public IntPtr Window; public uint Func; public string From, To; public ushort Flags; public int Aborted; public IntPtr Names; public string Title; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperation(ref FileOp op);
}

// Created skaters (.SKA), parks (.PRK) and tricks (.CAT) in the game's Save folder
public class SaveStore : Store
{
    public const int SkaterLimit = 75;      // the list for loading a skater
    public const int ParkLimit = 60;        // the Free Skate list
    public const int TrickLimit = 75;
    public const int CombinedLimit = 75;    // the online Save Park menu lists skaters and parks together

    static readonly Dictionary<string, Kind> Types = new Dictionary<string, Kind>(StringComparer.OrdinalIgnoreCase)
        { { ".ska", Kind.Skater }, { ".prk", Kind.Park }, { ".cat", Kind.Trick } };
    readonly Kind[] kinds;              // the ones this list is about

    public SaveStore(string root, params Kind[] kinds) : base(root) { this.kinds = kinds; }

    public override List<Item> Scan()
    {
        var found = new List<Item>();
        foreach (var dir in Folders())
            foreach (var f in Directory.GetFiles(dir))
            {
                Kind kind;
                if (!Types.TryGetValue(Path.GetExtension(f), out kind) || !kinds.Contains(kind)) continue;
                found.Add(Read(f, Short(dir)));
            }
        return found.OrderBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public static Item Read(string file, string folder)
    {
        return new Item
        {
            Kind = Types[Path.GetExtension(file)], Id = Path.GetFileName(file), Name = Path.GetFileNameWithoutExtension(file),
            Folder = folder, Want = folder == "", Saved = File.GetLastWriteTime(file), Files = { file }
        };
    }

    protected override void CheckLimits(List<Item> items)
    {
        CheckLimit(items, Kind.Skater, SkaterLimit, "skaters");
        CheckLimit(items, Kind.Park, ParkLimit, "parks");
        CheckLimit(items, Kind.Trick, TrickLimit, "tricks");
    }
}

// Imported levels. The game lists every <name>.level.json / <name>.level.dat directly in its User folder,
// and rewrites manifest_levels.dat itself on every start.
public class LevelStore : Store
{
    public const int Limit = 80;
    public const int Steady = 70;       // players have had crashes with more on than this
    string Data { get { return Path.Combine(Root, "Data"); } }

    public LevelStore(string root) : base(root) { }

    protected override bool OffLimits(string top) { return top.Equals("Data", StringComparison.OrdinalIgnoreCase); }
    protected override void CheckLimits(List<Item> items) { CheckLimit(items, Kind.Level, Limit, "levels"); }

    public override List<Item> Scan()
    {
        var found = new Dictionary<string, Item>();
        foreach (var dir in Folders())
        {
            string folder = Short(dir);
            foreach (var f in Directory.GetFiles(dir))
            {
                var m = Regex.Match(Path.GetFileName(f), @"^(.+)\.level\.(json|dat)$", RegexOptions.IgnoreCase);
                if (!m.Success) continue;
                var l = new Item { Id = m.Groups[1].Value, Folder = folder, Want = folder == "" };
                Item have;
                if (found.TryGetValue(l.Key, out have)) l = have; else found[l.Key] = l;
                l.Files.Add(f);
            }
        }
        foreach (var l in found.Values) { Read(l); FindMissing(l); }
        return found.Values.OrderBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    static readonly string[] Keys = { "level_name", "creator_name", "scene_name", "sky_scene_name",
                                      "level_pre", "level_scnpre", "level_colpre" };
    // the same settings' ids in a .level.dat
    static readonly uint[] Ids = { 0xC8F97AE8, 0x43F9159C, 0xBA7AEAFD, 0xF9D98B10, 0x57A72F8D, 0xCB762BCC, 0xA7590CDD };

    // Fills in what the level's own files say about it.
    public static void Read(Item l)
    {
        var v = new string[Keys.Length];
        string json = l.Files.FirstOrDefault(f => f.EndsWith(".json", StringComparison.OrdinalIgnoreCase));
        string dat = l.Files.FirstOrDefault(f => f.EndsWith(".dat", StringComparison.OrdinalIgnoreCase));
        if (json != null)
        {
            // Not a strict JSON reader: these files have a comma after the last item.
            string t = File.ReadAllText(json);
            for (int i = 0; i < v.Length; i++)
            {
                var m = Regex.Match(t, "\"" + Keys[i] + "\"\\s*:\\s*\"((?:\\\\.|[^\"\\\\])*)\"");
                if (m.Success) v[i] = Regex.Replace(m.Groups[1].Value, @"\\(.)", "$1");
            }
        }
        if (dat != null && v.All(x => x == null))   // some levels come with only the .dat
        {
            byte[] b = File.ReadAllBytes(dat);
            for (int i = 0; i < v.Length; i++) v[i] = DatString(b, Ids[i]);
        }
        l.Name = string.IsNullOrWhiteSpace(v[0]) ? l.Id : v[0].Trim();
        l.Creator = v[1] ?? "";
        l.Scene = SafeName(v[2]) ?? l.Id;
        l.Sky = SafeName(v[3]);
        l.Archives = v.Skip(4).Select(SafeName).Where(x => x != null)
                      .Select(x => Path.ChangeExtension(x, ".prx")).ToArray();
    }

    void FindMissing(Item l)
    {
        if (l.Archives.Length > 0) l.Missing.AddRange(l.Archives.Where(a => !HasArchive(a)));
        else if (!HasLoose(l.Scene)) l.Missing.Add("Levels\\" + l.Scene);
    }

    public bool HasArchive(string name) { return File.Exists(Path.Combine(Data, "Pre", name)) || FindParked("Pre", name) != null; }
    public bool HasLoose(string scene) { return HasFiles(Path.Combine(Data, "Levels", scene)) || FindParked("Levels", scene) != null; }

    // The folders in Data\Levels a level can have. Some come with a sky folder that their settings don't name.
    public static IEnumerable<string> LooseFolders(Item l)
    {
        return new[] { l.Scene, l.Sky, l.Scene + "_sky", l.Id, l.Id + "_sky" }.Where(x => x != null).Distinct(StringComparer.OrdinalIgnoreCase);
    }

    static string DatString(byte[] b, uint id)
    {
        for (int i = 8; i + 5 < b.Length; i++)
            if (b[i] == 3 && BitConverter.ToUInt32(b, i + 1) == id)
            {
                int s = i + 5, e = s;
                while (e < b.Length && b[e] != 0) e++;
                return Encoding.Default.GetString(b, s, e - s);
            }
        return null;
    }

    static bool HasFiles(string dir) { return Directory.Exists(dir) && Directory.EnumerateFiles(dir).Any(); }

    // Every copy there is of something in the Data folder, given as "Pre\\x.prx" or "Levels\\x": the one the game reads first
    public IEnumerable<string> Copies(string rel)
    {
        return new[] { Data }.Concat(ParkedRoots()).Select(r => Path.Combine(r, rel)).Where(p => File.Exists(p) || Directory.Exists(p));
    }

    // Level data put away by hand: Data\<some folder>\Pre, \Levels, \Sounds, \Models (such as Data\UNUSED)
    IEnumerable<string> ParkedRoots()
    {
        if (!Directory.Exists(Data)) return new string[0];
        return Directory.GetDirectories(Data).Where(d => Directory.Exists(Path.Combine(d, "Pre")));
    }

    string FindParked(string kind, string name)
    {
        foreach (var r in ParkedRoots())
        {
            string p = Path.Combine(r, kind, name);
            if (File.Exists(p) || HasFiles(p)) return p;
        }
        return null;
    }

    // Archives and level folders that no other level names. Sounds and models are never on this list,
    // because there is no telling which levels use them.
    protected override IEnumerable<string> OwnData(List<Item> gone, List<Item> rest)
    {
        var roots = new[] { Data }.Concat(ParkedRoots()).ToList();
        Func<string, Func<Item, IEnumerable<string>>, IEnumerable<string>> own = (kind, names) =>
            gone.SelectMany(names).Except(rest.SelectMany(names), StringComparer.OrdinalIgnoreCase)
                .Where(n => n == n.TrimEnd('.', ' '))       // Windows drops these, which would make it another name
                .SelectMany(n => roots.Select(r => Path.Combine(r, kind, n)));
        return own("Pre", l => l.Archives).Where(File.Exists).Concat(own("Levels", LooseFolders).Where(Directory.Exists));
    }

    // Brings back data that was put away by hand.
    protected override void PlanData(List<Item> on, Mover mover)
    {
        foreach (var l in on)
        {
            foreach (var a in l.Archives)
                if (!File.Exists(Path.Combine(Data, "Pre", a)))
                {
                    string p = FindParked("Pre", a);
                    if (p != null) mover.Add(p, Path.Combine(Data, "Pre", a), null);
                }
            foreach (var d in LooseFolders(l))
            {
                string p = FindParked("Levels", d);
                if (p != null) mover.AddTree(p, Path.Combine(Data, "Levels", d));
            }
        }
        // Sounds, models and the like can't be matched to a level: their folders can have unrelated names,
        // and some levels share them. So they all come back when any level is turned on; unused ones do no harm. Nothing puts them away.
        if (on.Count > 0)
            foreach (var r in ParkedRoots())
                foreach (var kind in Directory.GetDirectories(r).Select(Path.GetFileName))
                    if (!new[] { "pre", "levels", "music" }.Contains(kind.ToLowerInvariant()))
                        mover.AddTree(Path.Combine(r, kind), Path.Combine(Data, kind));
    }
}
