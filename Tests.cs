// Runs the moves on a made-up User folder under build\.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

static class Tests
{
    static string U; static int bad;
    static void Ok(bool b, string what) { if (!b) bad++; Console.WriteLine((b ? "ok    " : "FAIL  ") + what); }
    static void Put(string rel, string text) { var p = Path.Combine(U, rel); Directory.CreateDirectory(Path.GetDirectoryName(p)); File.WriteAllText(p, text); }
    static bool Has(string rel) { return File.Exists(Path.Combine(U, rel)); }
    static void Add(string folder, string stem, string pre, bool dat)
    {
        Put(Path.Combine(folder, stem + ".level.json"), "{\n\t\"level_name\": \"Name " + stem + "\",\n\t\"scene_name\": \"" + stem + "\",\n\t\"level_pre\": \"" + stem +
            "_scripts.pre\",\n\t\"level_scnpre\": \"" + stem + "scn.pre\",\n\t\"level_colpre\": \"" + stem + "col.pre\",\n}");
        if (dat) Put(Path.Combine(folder, stem + ".level.dat"), "dat " + stem);
        if (pre != null) foreach (var s in new[] { "_scripts", "scn", "col" }) Put(Path.Combine(pre, stem + s + ".prx"), stem + s);
    }
    static string Snap() { return string.Join("\n", Directory.GetFiles(U, "*", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal).Select(f => f + "=" + File.ReadAllText(f))); }
    static string Throws(Action a) { try { a(); } catch (ManagerError e) { return e.Message; } return null; }

    static void Saves()
    {
        for (int i = 0; i < 40; i++) { Put("S" + i + ".SKA", "s"); Put("P" + i + ".PRK", "p"); }
        Put("Same.SKA", "s"); Put("Same.PRK", "p"); Put("Trick.CAT", "c"); Put("Online Prefs.NWS", "n");
        for (int i = 0; i < 40; i++) Put("Old\\OldS" + i + ".SKA", "s");
        Put("Old\\S0.SKA", "older");
        var st = new SaveStore(U, Kind.Skater, Kind.Park);
        st.MakeDefaultFolder();
        Ok(Directory.Exists(Path.Combine(U, "Disabled")) && st.FolderNames().SequenceEqual(new[] { "Disabled", "Old" }), "Disabled is made and listed while empty");
        var ls = st.Scan(); string before = Snap();
        Ok(ls.Count(l => l.Active && l.Kind == Kind.Skater) == 41 && ls.Count(l => l.Active && l.Kind == Kind.Park) == 41 && ls.Count == 123, "finds skaters and parks, nothing else");
        ls.First(l => l.Id == "Same.SKA").Want = false;
        var mv = st.Plan(ls, "Disabled"); Store.Run(mv);
        Ok(Has("Disabled\\Same.SKA") && !Has("Same.SKA") && Has("Same.PRK"), "a skater moves without the park of the same name");
        Store.Run(Store.Reverse(mv));
        Ok(Snap() == before, "undo puts it back");
        ls = st.Scan();
        foreach (var l in ls.Where(l => l.Name.StartsWith("OldS"))) l.Want = true;
        Ok((Throws(() => st.Plan(ls, "Disabled")) ?? "").Contains("81 skaters"), "more than 75 skaters is refused");
        foreach (var l in ls.Where(l => l.Kind == Kind.Skater && l.Active).Take(6)) l.Want = false;
        Ok(st.Plan(ls, "Disabled").Count == 46, "75 skaters with 41 parks is allowed (only the park menu suffers)");
        for (int i = 0; i < 20; i++) Put("Old\\OldP" + i + ".PRK", "p");
        ls = st.Scan();
        foreach (var l in ls.Where(l => l.Name.StartsWith("OldP"))) l.Want = true;
        Ok((Throws(() => st.Plan(ls, "Disabled")) ?? "").Contains("61 parks"), "more than 60 parks is refused");
        ls = st.Scan(); ls.First(l => l.Folder == "Old" && l.Id == "S0.SKA").Want = true;
        Ok(Throws(() => st.Plan(ls, "Disabled")) != null, "a skater can't replace an active one of the same name");
        ls.First(l => l.Active && l.Id == "S0.SKA").Want = false;
        mv = st.Plan(ls, "Disabled"); Store.Run(mv);
        Ok(File.ReadAllText(Path.Combine(U, "S0.SKA")) == "older" && Has("Disabled\\S0.SKA"), "but can swap with it");

        var tr = new SaveStore(U, Kind.Trick);
        ls = tr.Scan(); before = Snap();
        Ok(ls.Count == 1 && ls[0].Name == "Trick", "the trick list has only tricks");
        ls[0].Want = false; mv = tr.Plan(ls, "Disabled"); Store.Run(mv);
        Ok(Has("Disabled\\Trick.CAT") && !Has("Trick.CAT") && Has("Same.SKA") && Has("Same.PRK"), "a trick is turned off alone");
        Store.Run(Store.Reverse(mv));
        Ok(Snap() == before, "undo puts it back");
        for (int i = 0; i < 75; i++) Put("Old\\T" + i + ".CAT", "c");
        ls = tr.Scan(); foreach (var l in ls) l.Want = true;
        Ok((Throws(() => tr.Plan(ls, "Disabled")) ?? "").Contains("76 tricks"), "more than 75 tricks is refused");
    }

    static int Main()
    {
        U = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "testuser");
        if (Directory.Exists(U)) Directory.Delete(U, true);
        for (int i = 0; i < 78; i++) Add("", "Lev" + i, "Data\\Pre", true);
        Add("PARKED", "Old", "Data\\UNUSED\\Pre", true);
        Put("Data\\UNUSED\\Levels\\Old\\Old.qb", "q"); Put("Data\\UNUSED\\Sounds\\x\\a.snd", "s"); Put("Data\\UNUSED\\Music\\m.bik", "m");
        Put("Data\\UNUSED\\Sounds\\x\\b.snd", "parked"); Put("Data\\Sounds\\x\\b.snd", "current");
        Add("PARKED\\deep", "Gone", null, false);
        Add("PARKED", "Lev1", null, false);
        var d = new List<byte> { 1, 2, 3, 4, 2, 0, 0, 0, 3, 0xe8, 0x7a, 0xf9, 0xc8 };
        d.AddRange(System.Text.Encoding.ASCII.GetBytes("Dat Only\0\0"));
        File.WriteAllBytes(Path.Combine(U, "PARKED\\DatOnly.level.dat"), d.ToArray());
        Put("Data\\Levels\\DatOnly\\x.qb", "q");
        Put("manifest_levels.dat", "m");

        var st = new LevelStore(U);
        var ls = st.Scan();
        Func<string, Item> L = n => ls.First(x => x.Name == n);
        string before = Snap();
        Ok(ls.Count == 82 && ls.Count(l => l.Active) == 78, "finds active and inactive levels");
        Ok(L("Name Old").Missing.Count == 0, "parked archives count as there");
        Ok(L("Name Gone").Missing.Count == 3, "missing archives are noticed");
        Ok(L("Dat Only").Missing.Count == 0, "a level with only a .dat is named from it");

        L("Name Old").Want = L("Dat Only").Want = L("Name Gone").Want = true;
        Ok(Throws(() => st.Plan(ls, "PARKED")) != null, "81 is refused");
        L("Name Lev0").Want = L("Name Gone").Want = false;
        var mv = st.Plan(ls, "Mirrored");
        Store.Run(mv);
        Ok(Has("Old.level.json") && Has("Old.level.dat") && Has("DatOnly.level.dat") && !Has("PARKED\\Old.level.json"), "turned on");
        Ok(Has("Data\\Pre\\Oldscn.prx") && Has("Data\\Levels\\Old\\Old.qb") && Has("Data\\Sounds\\x\\a.snd"), "parked data came back");
        Ok(File.ReadAllText(Path.Combine(U, "Data\\Sounds\\x\\b.snd")) == "current" && Has("Data\\UNUSED\\Sounds\\x\\b.snd"), "nothing overwritten");
        Ok(Has("Data\\UNUSED\\Music\\m.bik"), "music left alone");
        Ok(!Has("Lev0.level.json") && Has("Mirrored\\Lev0.level.json") && Has("Mirrored\\Lev0.level.dat") && Has("Data\\Pre\\Lev0scn.prx"), "turned off, archives stay");
        Store.Run(Store.Reverse(mv));
        Ok(Snap() == before, "undo puts every file back");

        ls = st.Scan();
        ls.First(x => x.Active && x.Id == "Lev1").Want = false;
        Ok(Throws(() => st.Plan(ls, "PARKED")) != null, "same file name in the folder is refused");
        ls = st.Scan();
        ls.First(x => !x.Active && x.Id == "Lev1").Want = true;
        Ok(Throws(() => st.Plan(ls, "PARKED")) != null, "same file name twice active is refused");
        ls = st.Scan(); L("Name Lev0").Want = false;
        foreach (var n in new[] { "", "Data", "data\\x", "..", "a\\..\\..\\b", "C:\\x", "\\x", "nul", "a/b" })
            Ok(Throws(() => st.Plan(ls, n)) != null, "folder name refused: \"" + n + "\"");

        ls = st.Scan(); L("Name Lev5").Want = L("Name Lev6").Want = false;
        mv = st.Plan(ls, "New");
        using (File.Open(Path.Combine(U, "Lev6.level.dat"), FileMode.Open, FileAccess.Read, FileShare.None))
            Ok((Throws(() => Store.Run(mv)) ?? "").Contains("put back"), "a locked file stops it");
        Ok(Snap() == before, "and everything is put back");

        // already over the limit: turning some off must work even if it's still over after
        for (int i = 100; i < 110; i++) Add("", "Lev" + i, "Data\\Pre", true);
        ls = st.Scan(); L("Name Lev5").Want = false;
        Ok(st.Plan(ls, "New").Count == 2, "over the limit, levels can still be turned off");
        Directory.Delete(U, true);

        Saves();
        Directory.Delete(U, true);
        Console.WriteLine(bad == 0 ? "ALL PASS" : bad + " FAILED");
        return bad;
    }
}
