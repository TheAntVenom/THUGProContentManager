// Runs the moves on a made-up User folder under build\.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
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

    static void Zip(string name, params string[] entries)
    {
        using (var z = ZipFile.Open(Path.Combine(U, name), ZipArchiveMode.Create))
            foreach (var e in entries)
                using (var w = new StreamWriter(z.CreateEntry(e.Split('=')[0]).Open())) w.Write(e.Contains('=') ? e.Split('=')[1] : "x");
    }

    static string Say(List<Found> f) { return string.Join(" ", f.Select(x => x.Item.Id + ":" + x.State + (x.Want ? "+" : ""))); }

    static void Imports()
    {
        string root = U, game = Path.Combine(U, "game"), src = Path.Combine(U, "src");
        // the game has levels Mine (off), Broken (an archive missing) and Vary, and a park
        U = Path.Combine(game, "User");
        Add("Disabled", "Mine", "Data\\Pre", true); Add("", "Broken", null, false); Add("", "Vary", "Data\\Pre", false);
        Put("Data\\Sounds\\s\\a.snd", "mine");
        U = Path.Combine(game, "Save");
        Put("Old\\Park.PRK", new string('p', 35840)); Put("Same.PRK", new string('q', 35840));
        string before = null;
        // a pack with a folder on top, and things that aren't for the game
        U = Path.Combine(src, "Pack\\Cool Pack\\User");
        Add("", "Fresh", "Data\\Pre", true); Add("", "Mine", "Data\\Pre", false); Add("", "Broken", "Data\\Pre", false); Add("", "Vary", "Data\\Pre", false);
        Put("Data\\Pre\\Varyscn.prx", "other"); Add("", "Holey", null, true);
        Put("Data\\Sounds\\s\\a.snd", "theirs"); Put("Data\\Sounds\\s\\b.snd", "b"); Put("Data\\Models\\m\\m.mdl.xbx", "m"); Put("Data\\Models\\m\\evil.exe", "e");
        Put("Data\\Levels\\Fresh\\Fresh.qb", "q"); Put("Data\\Levels\\Fresh_Sky\\s.scn.xbx", "q"); Put("Data\\Levels\\Stranger\\Stranger.qb", "q"); Put("Data\\Music\\m.bik", "m");
        Put("Data\\Pre\\stray.prx", "s"); Put("readme.txt", "r"); Put("Data\\anim\\walk.ska", "anim");
        // another pack in the same go, without sounds, whose archives must not be mixed up with the first
        U = Path.Combine(src, "Pack2"); Add("User", "Fresh", "User\\Data\\Pre", true); Add("User", "Second", "User\\Data\\Pre", true);
        // loose saves, one of them wrong
        U = Path.Combine(src, "saves");
        Put("a\\Guy.SKA", new string('g', 90112)); Put("a\\Park.PRK", new string('p', 35840)); Put("a\\Same.PRK", new string('z', 35840)); Put("a\\Bad.CAT", "short"); Put("b\\Flip.CAT", new string('f', 34816));
        U = src;
        Zip("in.zip", "User/Zipped.level.json={\"level_name\": \"Zip Level\", \"scene_name\": \"Zipped\", \"level_pre\": \"Zipped_scripts.pre\"}", "User/Data/Pre/Zipped_scripts.prx",
            "../../escape.prx", "..\\escape2.prx", "C:/escape3.prx", "User/run.exe");
        Zip("holiday.zip", "photo.jpg", "a/b.txt");
        File.WriteAllText(Path.Combine(src, "broken.rar"), "not an archive");
        U = root; before = Snap();

        var job = new Job();
        Added added;
        using (var im = new Importer(game, job))
        {
            var f = im.Find(new[] { Path.Combine(src, "Pack"), Path.Combine(src, "Pack2"), Path.Combine(src, "saves"), Path.Combine(src, "in.zip"), Path.Combine(src, "holiday.zip"), Path.Combine(src, "broken.rar") });
            string got = Say(f);
            Ok(got == "Broken:Repair+ Fresh:New+ Holey:Incomplete Mine:Have Second:New+ Vary:Different Zipped:New+ Guy.SKA:New+ Park.PRK:Have Same.PRK:Different Flip.CAT:New+", "import finds and sorts everything: " + got);
            Ok(im.Notes.Count == 2 && im.Notes.Any(n => n.Contains("broken.rar")) && im.Notes.Any(n => n.Contains("right size")), "says what it couldn't use");
            Ok(Snap() == before, "looking changes nothing");
            Ok(Throws(() => im.Copy(f, "Data")) != null && Throws(() => im.Copy(f, "..\\x")) != null && Snap() == before, "bad folder names are refused");
            added = im.Copy(f.Where(x => x.Want).ToList(), "New stuff");
        }
        U = game;
        Ok(Has("User\\New stuff\\Fresh.level.json") && Has("User\\New stuff\\Fresh.level.dat") && Has("User\\New stuff\\Zipped.level.json") && Has("User\\New stuff\\Second.level.json") && !Has("User\\Fresh.level.json"), "levels come in turned off");
        Ok(new[] { "_scripts", "scn", "col" }.All(x => Has("User\\Data\\Pre\\Fresh" + x + ".prx") && Has("User\\Data\\Pre\\Broken" + x + ".prx") && Has("User\\Data\\Pre\\Second" + x + ".prx")), "with their archives");
        Ok(!Has("User\\New stuff\\Broken.level.json"), "a repaired level isn't doubled");
        Ok(Has("User\\Data\\Levels\\Fresh\\Fresh.qb") && Has("User\\Data\\Levels\\Fresh_Sky\\s.scn.xbx") && Has("User\\Data\\Sounds\\s\\b.snd") && Has("User\\Data\\Models\\m\\m.mdl.xbx"), "with their sky, sounds and models");
        Ok(File.ReadAllText(Path.Combine(U, "User\\Data\\Sounds\\s\\a.snd")) == "mine" && File.ReadAllText(Path.Combine(U, "User\\Data\\Pre\\Varyscn.prx")) == "Varyscn", "nothing replaced");
        Ok(!Has("User\\Data\\Models\\m\\evil.exe") && !Has("User\\Data\\Music\\m.bik") && !Has("User\\Data\\Pre\\stray.prx") && !Has("User\\Data\\Levels\\Stranger\\Stranger.qb"), "nothing extra");
        Ok(Has("Save\\New stuff\\Guy.SKA") && Has("Save\\New stuff\\Flip.CAT") && !Has("Save\\New stuff\\Park.PRK"), "saves come in turned off");
        Ok(!Directory.GetFiles(root, "escape*", SearchOption.AllDirectories).Any() && !Directory.GetDirectories(Path.GetTempPath(), "TPCM-*").Any(), "nothing escapes the zip, and the temporary folder is gone");
        var st = new LevelStore(Path.Combine(game, "User")); var ls = st.Scan();
        Ok(ls.Where(l => l.Id != "Holey").All(l => l.Missing.Count == 0), "everything imported is complete");
        U = root;
        Ok(added.Remove() == 0 && Snap() == before && !Directory.Exists(Path.Combine(game, "User\\New stuff")), "undo takes away exactly what came in");

        using (var im = new Importer(game, job))
        {
            var f = im.Find(new[] { Path.Combine(src, "Pack2\\User\\Second.level.json"), Path.Combine(src, "saves\\a\\Guy.SKA") });
            Ok(Say(f) == "Second:New+ Guy.SKA:New+" && f[0].Own.Count == 3, "single files work, and a level file finds its data");
            job.Cancel = true;
            bool stopped = false; try { im.Copy(f, "X"); } catch (OperationCanceledException) { stopped = true; }
            Ok(stopped && Snap() == before, "cancelling leaves nothing");
            job.Cancel = false;
            using (File.Open(Path.Combine(src, "saves\\a\\Guy.SKA"), FileMode.Open, FileAccess.Read, FileShare.None))
                Ok((Throws(() => im.Copy(f, "X")) ?? "").Contains("Nothing was imported") && !Directory.Exists(Path.Combine(game, "User\\X")), "a file that can't be read stops it, and nothing stays");
        }
        Ok(Snap() == before, "and all is as it was");
    }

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

    static void Replacing()
    {
        string root = U, game = Path.Combine(U, "game"), src = Path.Combine(U, "src"), user = Path.Combine(game, "User");
        U = user;
        // On is active, with a stale parked archive and an archive only it uses; Off is turned off; Loose has no archives
        Add("", "On", "Data\\Pre", true); Put("Data\\UNUSED\\Pre\\Oncol.prx", "stale");
        Put("On.level.json", File.ReadAllText(Path.Combine(U, "On.level.json")).Replace("Oncol.pre", "OnOldcol.pre")); Put("Data\\Pre\\OnOldcol.prx", "old");
        Add("Off", "Off", "Data\\Pre", true); Put("Off\\DatOnly.level.dat", "old dat"); Put("Data\\Levels\\DatOnly\\a.qb", "same");
        Put("Loose.level.json", "{ \"scene_name\": \"Loose\", }"); Put("Data\\Levels\\Loose\\a.qb", "old"); Put("Data\\Levels\\Loose\\gone.qb", "old"); Put("Data\\UNUSED\\Levels\\Loose\\b.qb", "stale");
        Add("", "Same", "Data\\Pre", true); Add("", "Part", "Data\\Pre", false); Add("", "Twice", "Data\\Pre", false); Add("Off", "Twice", null, false);
        Add("", "Lender", "Data\\Pre", false); Put("Borrower.level.json", "{ \"level_pre\": \"Lenderscn.pre\" }");
        Put("Data\\Sounds\\s\\a.snd", "mine");
        U = Path.Combine(game, "Save"); Put("Guy.SKA", new string('a', 90112));
        U = Path.Combine(src, "User");
        foreach (var n in new[] { "On", "Off", "Same", "Part", "Twice", "Lender" }) Add("", n, "Data\\Pre", n != "Off");
        foreach (var n in new[] { "On", "Off", "Part", "Twice", "Lender" }) Put("Data\\Pre\\" + n + "scn.prx", "new");
        File.Delete(Path.Combine(U, "Data\\Pre\\Partcol.prx"));
        Put("DatOnly.level.dat", "new dat"); Put("Data\\Levels\\DatOnly\\a.qb", "same");
        Put("Loose.level.json", "{ \"scene_name\": \"Loose\", }"); Put("Data\\Levels\\Loose\\a.qb", "new"); Put("Data\\Levels\\Loose\\sub\\new.qb", "new");
        Put("Data\\Sounds\\s\\a.snd", "theirs"); Put("Data\\Sounds\\s\\b.snd", "b"); Put("Guy.SKA", new string('b', 90112));
        U = root; string before = Snap();
        Func<string, string> read = f => { var p = Path.Combine(user, f); return File.Exists(p) ? File.ReadAllText(p) : null; };
        Func<bool> clean = () => Directory.GetDirectories(game).Length == 2;

        using (var im = new Importer(game, new Job()))
        {
            var f = im.Find(new[] { src, src });
            string got = string.Join(" ", f.Select(x => x.Item.Id + ":" + x.State + (x.Replaces ? "!" : "") + (x.Want ? "+" : "")));
            Ok(got == "DatOnly:Different! Loose:Different! Lender:Different Off:Different! On:Different! Part:Different Same:Have Twice:Different Guy.SKA:Different", "import tells what it can replace: " + got);
            Ok(f.First(x => x.Item.Id == "Lender").Why.Contains("Borrower") && f.First(x => x.Item.Id == "Part").Why.Contains("missing") && f.First(x => x.Item.Id == "Twice").Why.Contains("two"), "and says why it can't");
            var pick = f.Where(x => x.Replaces).ToList();

            using (File.Open(Path.Combine(user, "Data\\Pre\\Onscn.prx"), FileMode.Open, FileAccess.Read, FileShare.None))
                Ok(Throws(() => { try { im.Copy(pick, "Disabled"); } catch (IOException e) { throw new ManagerError(e.Message); } }) != null, "a file in use stops a replace");
            Ok(Snap() == before && clean(), "with every old file back");
            // locked against moving only, so it fails halfway through the moves
            using (File.Open(Path.Combine(user, "Data\\Pre\\Offscn.prx"), FileMode.Open, FileAccess.Read, FileShare.Read))
                Ok((Throws(() => im.Copy(pick, "Disabled")) ?? "").Contains("Nothing was imported"), "failing halfway stops it too");
            Ok(Snap() == before && clean(), "again with every old file back");

            var added = im.Copy(pick, "Disabled");
            Ok(added.Replaced == 4 && added.OldSounds == 1 && read("Data\\Sounds\\s\\a.snd") == "mine" && read("Data\\Sounds\\s\\b.snd") == "b", "replaces four, keeps the sounds you have and adds new ones");
            Ok(read("On.level.json").Contains("Oncol.pre") && read("Data\\Pre\\Onscn.prx") == "new" && read("Data\\Pre\\Oncol.prx") == "Oncol" && read("Data\\UNUSED\\Pre\\Oncol.prx") == null && read("Data\\Pre\\OnOldcol.prx") == null, "nothing of the old version is left in use");
            Ok(read("Off\\Off.level.json") != null && read("Off.level.json") == null && read("Off\\Off.level.dat") == null && read("Data\\Pre\\Offscn.prx") == "new", "a level that is off stays off, and its old .dat goes");
            Ok(read("Off\\DatOnly.level.dat") == "new dat", "a level with only a .dat is replaced");
            Ok(read("Data\\Levels\\Loose\\a.qb") == "new" && read("Data\\Levels\\Loose\\sub\\new.qb") == "new" && read("Data\\Levels\\Loose\\gone.qb") == null && read("Data\\UNUSED\\Levels\\Loose\\b.qb") == null, "a level folder is replaced whole");
            using (var again = new Importer(game, new Job()))
                Ok(again.Find(new[] { src }).Where(x => pick.Any(p => p.Item.Id == x.Item.Id)).All(x => x.State == State.Have), "importing it again finds nothing to replace");
            using (var old = new Importer(game, new Job()))
                Ok(Say(old.Find(new[] { added.Hold })).Split(' ').Count(x => x.EndsWith(":Different")) == 4, "the old versions can be imported again");
            File.WriteAllText(Path.Combine(user, "Off\\Off.level.dat"), "written by the game");
            Ok(added.Remove() == 0 && Snap() == before && clean(), "undo brings the old versions back exactly");
        }
    }

    static void Where()
    {
        Directory.CreateDirectory(U);
        Ok(!Install.Valid(U) && !Install.Valid(Path.Combine(U, "nowhere")), "a folder without THUG Pro isn't taken for it");
        Put("a\\thugpro.EXE", "x"); Put("b\\User\\x", "x");
        Ok(Install.Valid(Path.Combine(U, "a")) && Install.Valid(Path.Combine(U, "b")), "one with it is");
        string before = Snap();
        Ok(Install.CanWrite(Path.Combine(U, "b")) && Snap() == before, "trying whether a folder can be changed leaves nothing");
    }

    // Only the plan: really deleting would fill the Recycle Bin with test files on every build.
    static void Deleting()
    {
        Add("", "One", "Data\\Pre", true); Add("Off", "Two", "Data\\UNUSED\\Pre", true); Add("", "Same", "Data\\Pre", false); Add("Off", "Same", null, false);
        Put("Data\\Levels\\One\\One.qb", "q"); Put("Data\\Levels\\One_sky\\s", "q"); Put("Data\\Levels\\Other\\o", "q"); Put("Data\\Sounds\\One\\a.snd", "s");
        // this one uses an archive and the sky of One
        Put("Thief.level.json", "{ \"scene_name\": \"Thief\", \"sky_scene_name\": \"one_SKY\", \"level_pre\": \"ONEscn.pre\", }");
        var st = new LevelStore(U); string before = Snap();
        Func<Removal, string> show = r => string.Join(" ", r.Listed.Concat(r.Data).Select(p => p.Substring(U.Length + 1)).OrderBy(x => x, StringComparer.Ordinal));
        string got = show(st.PlanDelete(new[] { "\\one" }));
        Ok(got == "Data\\Levels\\One Data\\Pre\\One_scripts.prx Data\\Pre\\Onecol.prx One.level.dat One.level.json", "deleting takes a level's own data, not what another uses: " + got);
        got = show(st.PlanDelete(new[] { "\\one", "\\thief" }));
        Ok(got.Contains("Onescn.prx") && got.Contains("One_sky") && !got.Contains("Sounds"), "deleting both takes the rest, but never sounds");
        got = show(st.PlanDelete(new[] { "off\\two" }));
        Ok(got == "Data\\UNUSED\\Pre\\Two_scripts.prx Data\\UNUSED\\Pre\\Twocol.prx Data\\UNUSED\\Pre\\Twoscn.prx Off\\Two.level.dat Off\\Two.level.json", "parked data goes too");
        Ok(show(st.PlanDelete(new[] { "off\\same" })) == "Off\\Same.level.json", "a second copy goes without the data the first needs");
        Ok(Throws(() => st.PlanDelete(new[] { "\\one", "\\nothere" })) != null, "files that changed meanwhile stop it");
        var r1 = st.PlanDelete(new[] { "\\one" });
        using (File.Open(Path.Combine(U, "Data\\Levels\\One\\One.qb"), FileMode.Open, FileAccess.Read, FileShare.Read))
            Ok((Throws(() => Store.Delete(r1, IntPtr.Zero)) ?? "").Contains("Nothing was deleted"), "a file in use stops it");
        Ok(Snap() == before, "and nothing is gone");
        Put("A.SKA", "a"); Put("A.PRK", "a");
        Ok(show(new SaveStore(U, Kind.Skater).PlanDelete(new[] { "\\a.ska" })) == "A.SKA", "a skater goes alone");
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
        Imports();
        Directory.Delete(U, true);
        Deleting();
        Directory.Delete(U, true);
        Replacing();
        Directory.Delete(U, true);
        Where();
        Directory.Delete(U, true);
        Console.WriteLine(bad == 0 ? "ALL PASS" : bad + " FAILED");
        return bad;
    }
}
