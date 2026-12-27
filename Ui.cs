using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("THUG Pro Content Manager")]
[assembly: AssemblyVersion("1.2.3.0")]

static class Look
{
    public static readonly Color Back = Color.FromArgb(30, 31, 34), Field = Color.FromArgb(43, 45, 49),
        Txt = Color.FromArgb(230, 230, 230), Dim = Color.FromArgb(150, 152, 157), Accent = Color.FromArgb(52, 101, 190),
        Sel = Color.FromArgb(58, 66, 84), Changed = Color.FromArgb(255, 200, 90), Bad = Color.FromArgb(255, 90, 80),
        Full = Color.FromArgb(255, 160, 60);

    public static FlowLayoutPanel Bar(DockStyle d)
    {
        return new FlowLayoutPanel { Dock = d, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(8, 6, 8, 6), BackColor = Back };
    }

    public static Label Caption(string t) { return new Label { Text = t, AutoSize = true, Margin = new Padding(3, 8, 3, 0) }; }

    public static void Dress(Control c)
    {
        c.BackColor = Field; c.ForeColor = Txt; c.Margin = new Padding(3, 5, 12, 3);
        var b = c as ComboBox;
        if (b != null) b.FlatStyle = FlatStyle.Flat; else ((TextBox)c).BorderStyle = BorderStyle.FixedSingle;
    }

    public static Button MakeButton(string t, EventHandler h)
    {
        var b = new Button { Text = t, AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = Field, ForeColor = Txt, Padding = new Padding(8, 1, 8, 1) };
        b.FlatAppearance.BorderColor = Color.FromArgb(75, 78, 84);
        if (h != null) b.Click += h;
        return b;
    }

    static readonly Icon AppIcon = new Icon(Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico"));

    public static void Window(Form f, string title)
    {
        f.AutoScaleDimensions = new SizeF(96, 96);
        f.AutoScaleMode = AutoScaleMode.Dpi;
        f.Font = new Font("Segoe UI", 9.75f);
        f.Text = title;
        f.BackColor = Back; f.ForeColor = Txt;
        f.Icon = AppIcon;
        f.StartPosition = f is MainForm ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent;
        f.HandleCreated += (s, e) =>
        {
            int on = 1;
            try { DwmSetWindowAttribute(f.Handle, 20, ref on, 4); } catch (Exception) { }     // dark title bar
        };
    }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int size);

    // A list with a tick box in front. Columns are given with their widths: "Level|32"
    public static DataGridView MakeGrid(IEnumerable<string> columns)
    {
        var grid = new DataGridView();
        grid.Dock = DockStyle.Fill;
        grid.BackgroundColor = Back; grid.GridColor = Field; grid.BorderStyle = BorderStyle.None;
        grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        grid.EnableHeadersVisualStyles = false;
        grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        grid.ColumnHeadersDefaultCellStyle.BackColor = grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Field;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = Txt;
        grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
        grid.DefaultCellStyle.BackColor = Back; grid.DefaultCellStyle.ForeColor = Txt;
        grid.DefaultCellStyle.SelectionBackColor = Sel;
        grid.RowHeadersVisible = false;
        grid.AllowUserToAddRows = grid.AllowUserToDeleteRows = grid.AllowUserToResizeRows = false;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grid.EditMode = DataGridViewEditMode.EditProgrammatically;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "On", FillWeight = 7, SortMode = DataGridViewColumnSortMode.Automatic });
        foreach (var c in columns)
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = c.Split('|')[0], FillWeight = int.Parse(c.Split('|')[1]) });
        // the grid flickers without this, and only lets itself be told this way
        typeof(DataGridView).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(grid, true, null);
        return grid;
    }

    // Clicking the box, double-clicking a row, or Space on the selected rows
    public static void OnTick(DataGridView grid, Action<DataGridViewRow[]> toggle)
    {
        grid.CellClick += (s, e) => { if (e.RowIndex >= 0 && e.ColumnIndex == 0) toggle(new[] { grid.Rows[e.RowIndex] }); };
        grid.CellDoubleClick += (s, e) => { if (e.RowIndex >= 0 && e.ColumnIndex > 0) toggle(new[] { grid.Rows[e.RowIndex] }); };
        grid.KeyDown += (s, e) =>
        {
            if (e.KeyCode != Keys.Space) return;
            e.Handled = true;
            toggle(grid.SelectedRows.Cast<DataGridViewRow>().ToArray());
        };
    }
}

// The list, counters and buttons for one folder of the game
abstract class Page : Panel
{
    readonly Store store;
    protected List<Item> items = new List<Item>();
    string signature = "";
    HashSet<string> imported = new HashSet<string>();
    const string JustImported = "Just imported";
    bool filling;
    readonly int lastCol;

    readonly TextBox search = new TextBox();
    readonly ComboBox show = new ComboBox(), folder = new ComboBox();
    readonly DataGridView grid;
    readonly FlowLayoutPanel info;
    readonly Label status = new Label();
    readonly Button apply, undoBtn, delete;
    readonly List<KeyValuePair<string, Func<Item, bool>>> filters = new List<KeyValuePair<string, Func<Item, bool>>>();

    protected abstract string[] Columns { get; }        // between the tick and "Now in", with their widths: "Level|32"
    protected abstract object[] Cells(Item l);
    public abstract void ShowCounts();

    public readonly string Title;
    public Action Changed = () => { }, ApplyAll, UndoAll;     // the window's: Apply and Undo cover every tab
    public Action<Page> Delete;

    protected Page(string title, Store store)
    {
        Title = title; this.store = store;
        Dock = DockStyle.Fill;

        var top = Look.Bar(DockStyle.Top);
        top.Controls.Add(Look.Caption("Find:"));
        search.Width = 190; Look.Dress(search); top.Controls.Add(search);
        top.Controls.Add(Look.Caption("Show:"));
        show.DropDownStyle = ComboBoxStyle.DropDownList; show.Width = 180; Look.Dress(show); top.Controls.Add(show);
        top.Controls.Add(Look.MakeButton("Tick all shown", (s, e) => SetShown(true)));
        top.Controls.Add(Look.MakeButton("Untick all shown", (s, e) => SetShown(false)));

        var bottom = Look.Bar(DockStyle.Bottom);
        bottom.Controls.Add(Look.Caption("Move unticked to folder:"));
        folder.Width = 190; Look.Dress(folder); bottom.Controls.Add(folder);
        apply = Look.MakeButton("Apply", (s, e) => ApplyAll());
        bottom.Controls.Add(apply);
        undoBtn = Look.MakeButton("Undo last", (s, e) => UndoAll());
        bottom.Controls.Add(undoBtn);
        delete = Look.MakeButton("Delete selected...", (s, e) => Delete(this));
        bottom.Controls.Add(delete);
        bottom.Controls.Add(Look.MakeButton("Open folder", (s, e) => Process.Start("explorer.exe", "\"" + store.Root + "\"")));

        info = Look.Bar(DockStyle.Bottom);
        status.AutoSize = true; status.Margin = new Padding(3, 4, 3, 2); status.ForeColor = Look.Dim;

        grid = Look.MakeGrid(Columns.Concat(new[] { "Now in|22" }));
        lastCol = grid.Columns.Count - 1;
        Controls.Add(grid); Controls.Add(info); Controls.Add(bottom); Controls.Add(top);

        search.TextChanged += (s, e) => Fill();
        show.SelectedIndexChanged += (s, e) => { if (!filling) Fill(); };
        Look.OnTick(grid, Toggle);
        grid.SelectionChanged += (s, e) => delete.Enabled = grid.SelectedRows.Count > 0;
        grid.KeyDown += (s, e) => { if (e.KeyCode == Keys.Delete && grid.SelectedRows.Count > 0) { e.Handled = true; Delete(this); } };
        delete.Enabled = false;
    }

    // Called once the page's own fields are set up
    protected void Begin()
    {
        info.Controls.Add(status);
        folder.Text = Store.DefaultFolder;
        try { store.MakeDefaultFolder(); } catch (Exception) { }    // Apply makes it when it is needed
        Reload(false);
    }

    protected Label Counter()
    {
        var l = new Label { AutoSize = true, Font = new Font("Segoe UI", 9.75f, FontStyle.Bold), Margin = new Padding(3, 4, 14, 2) };
        info.Controls.Add(l);
        return l;
    }

    // A thin upright line between two counters
    protected void Divider()
    {
        info.Controls.Add(new Label { AutoSize = false, Size = new Size(1, 17), BackColor = Color.FromArgb(95, 98, 105), Margin = new Padding(4, 5, 18, 2) });
    }

    protected Label Note()
    {
        if (info.Controls.Count > 0) info.SetFlowBreak(info.Controls[info.Controls.Count - 1], true);
        var l = new Label { AutoSize = true, Margin = new Padding(3, 4, 14, 2) };
        info.Controls.Add(l);
        info.SetFlowBreak(l, true);
        info.Resize += (s, e) => l.MaximumSize = new Size(info.ClientSize.Width - info.Padding.Horizontal - l.Margin.Horizontal, 0);
        return l;
    }

    protected static void SetCount(Label l, int n, int limit, string what)
    {
        l.Text = what + ": " + n + " of " + limit;
        l.ForeColor = n > limit ? Look.Bad : Look.Txt;
    }

    public void FocusList() { grid.Focus(); }

    public string[] FolderNames { get { return store.FolderNames(); } }
    public abstract bool Holds(Kind k);

    // Narrows the list to what an import just added, if any of it is for this tab.
    public void ShowImported(List<string> ids)
    {
        imported = new HashSet<string>(ids, StringComparer.OrdinalIgnoreCase);
        Reload(false);
        if (ids.Count == 0) return;
        search.Text = "";
        show.SelectedIndex = show.Items.IndexOf(JustImported);
    }

    // Reads the folder again. Ticks not applied yet are kept.
    public void Reload(bool onlyIfChanged)
    {
        List<Item> now;
        string[] folders;
        try { now = store.Scan(); folders = store.FolderNames(); }
        catch (Exception e) { status.Text = "Can't read the folder: " + e.Message; return; }
        string sig = string.Join("|", now.Select(l => l.Key + l.Name + l.Files.Count + "," + l.Missing.Count + l.Saved.Ticks)) + "|" + string.Join("|", folders);
        if (onlyIfChanged && sig == signature) return;
        signature = sig;
        var pending = new HashSet<string>(items.Where(l => l.Want != l.Active).Select(l => l.Key));
        foreach (var l in now) if (pending.Contains(l.Key)) l.Want = !l.Want;
        items = now;

        filling = true;
        string was = show.Text, typed = folder.Text;
        filters.Clear();
        Action<string, Func<Item, bool>> add = (t, f) => filters.Add(new KeyValuePair<string, Func<Item, bool>>(t, f));
        add("Everything", l => true);
        add("Ticked", l => l.Want);
        add("Not ticked", l => !l.Want);
        add("Changed", l => l.Want != l.Active);
        if (imported.Count > 0) add(JustImported, l => imported.Contains(l.Id));
        foreach (var name in folders) { string n = name; add("In " + n, l => l.Folder.Equals(n, StringComparison.OrdinalIgnoreCase)); }
        show.Items.Clear();
        show.Items.AddRange(filters.Select(f => (object)f.Key).ToArray());
        show.SelectedIndex = Math.Max(0, show.Items.IndexOf(was));
        folder.Items.Clear();
        folder.Items.AddRange(folders);
        folder.Text = typed;
        filling = false;
        Fill();
    }

    void Fill()
    {
        var sort = grid.SortedColumn;
        var dir = grid.SortOrder == SortOrder.Descending ? ListSortDirection.Descending : ListSortDirection.Ascending;
        string q = search.Text.Trim();
        var filter = filters[Math.Max(0, show.SelectedIndex)].Value;
        grid.Rows.Clear();
        foreach (var l in items.Where(filter))
        {
            if (new[] { l.Name, l.Id, l.Creator }.All(x => x.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) < 0)) continue;
            int i = grid.Rows.Add(new object[] { l.Want }.Concat(Cells(l)).Concat(new object[] { l.Active ? "Active" : l.Folder }).ToArray());
            grid.Rows[i].Tag = l;
            Colour(grid.Rows[i]);
        }
        if (sort != null) grid.Sort(sort, dir);
        grid.ClearSelection();
        Counts();
    }

    void Colour(DataGridViewRow r)
    {
        var l = (Item)r.Tag;
        r.Cells[0].Value = l.Want;
        r.DefaultCellStyle.ForeColor = r.DefaultCellStyle.SelectionForeColor = l.Want != l.Active ? Look.Changed : l.Want ? Look.Txt : Look.Dim;
        if (l.Missing.Count == 0) return;
        r.Cells[lastCol].Value = (l.Active ? "Active" : l.Folder) + " (files missing)";
        r.Cells[lastCol].Style.ForeColor = r.Cells[lastCol].Style.SelectionForeColor = Look.Bad;
        foreach (DataGridViewCell x in r.Cells) x.ToolTipText = "Missing: " + string.Join(", ", l.Missing);
    }

    void Toggle(DataGridViewRow[] rows)
    {
        if (rows.Length == 0) return;
        bool to = !rows.All(r => ((Item)r.Tag).Want);
        foreach (var r in rows) { ((Item)r.Tag).Want = to; Colour(r); }
        Counts();
    }

    void SetShown(bool to)
    {
        foreach (DataGridViewRow r in grid.Rows) { ((Item)r.Tag).Want = to; Colour(r); }
        Counts();
    }

    void Counts() { Changed(); }

    public int Ticked { get { return items.Count(l => l.Want); } }
    public int TurnOn { get { return items.Count(l => l.Want && !l.Active); } }
    public int TurnOff { get { return items.Count(l => !l.Want && l.Active); } }
    public IEnumerable<Item> Broken { get { return items.Where(l => l.Want && !l.Active && l.Missing.Count > 0); } }
    public List<Move> Plan() { return store.Plan(items, folder.Text); }

    // The highlighted rows, whatever their ticks
    public Removal PlanDelete() { return store.PlanDelete(grid.SelectedRows.Cast<DataGridViewRow>().Select(r => ((Item)r.Tag).Key).ToList()); }

    // After the files moved: the ticks are done, so start again from what is on disk.
    public void Restart() { items.Clear(); Reload(false); }

    public void ShowState(string text, bool canApply, bool canUndo)
    {
        status.Text = text;
        apply.Enabled = canApply;
        apply.BackColor = canApply ? Look.Accent : Look.Field;
        undoBtn.Enabled = canUndo;
    }
}

class LevelPage : Page
{
    readonly Label count, note;
    public LevelPage(string root) : base("Levels", new LevelStore(root)) { count = Counter(); Begin(); note = Note(); }

    protected override string[] Columns { get { return new[] { "Level|32", "File name|25", "Made by|17" }; } }
    public override bool Holds(Kind k) { return k == Kind.Level; }
    protected override object[] Cells(Item l) { return new object[] { l.Name, l.Id, l.Creator }; }
    public override void ShowCounts()
    {
        SetCount(count, Ticked, LevelStore.Limit, "Levels");
        note.Visible = Ticked > LevelStore.Steady;
        if (!note.Visible) return;
        if (Ticked <= LevelStore.Limit) count.ForeColor = Look.Full;
        note.ForeColor = count.ForeColor;
        note.Text = "The game may crash with more than " + LevelStore.Steady + " levels on, even though its limit is " + LevelStore.Limit +
            ". If it does, untick at least " + (Ticked - LevelStore.Steady) + ".";
    }
}

// The skaters or the parks. Both tabs show the two together as well, because the online Save Park menu does.
class SavePage : Page
{
    readonly Label count, total, note;
    readonly int limit;
    readonly Kind kind;
    public SavePage Other;              // the tab with the other kind

    public SavePage(string root, Kind kind, string title, int limit) : base(title, new SaveStore(root, kind))
    {
        this.limit = limit; this.kind = kind;
        count = Counter(); Divider(); total = Counter(); note = Note();
        Begin();
    }

    protected override string[] Columns { get { return new[] { "Name|54", "Last saved|17" }; } }
    public override bool Holds(Kind k) { return k == kind; }
    protected override object[] Cells(Item l) { return new object[] { l.Name, l.Saved.ToString("yyyy-MM-dd") }; }

    public override void ShowCounts()
    {
        int n = Ticked + Other.Ticked, room = SaveStore.CombinedLimit - n;
        SetCount(count, Ticked, limit, Title);
        SetCount(total, n, SaveStore.CombinedLimit, "Both");
        if (room == 0) total.ForeColor = Look.Full;
        note.ForeColor = room < 0 ? Look.Bad : room == 0 ? Look.Full : Look.Dim;
        note.Text = room <= 0
            ? "You won't be able to save parks online: the game's online Save Park menu counts skaters and parks together, and stops at " +
              SaveStore.CombinedLimit + ". Untick at least " + (1 - room) + " (skaters or parks) to save a park there."
            : "The game's online Save Park menu counts skaters and parks together, and stops at " + SaveStore.CombinedLimit +
              ". There's room to save " + room + " more.";
    }
}

class TrickPage : Page
{
    readonly Label count;
    public TrickPage(string root) : base("Tricks", new SaveStore(root, Kind.Trick)) { count = Counter(); Begin(); }

    protected override string[] Columns { get { return new[] { "Trick|54", "Last saved|17" }; } }
    public override bool Holds(Kind k) { return k == Kind.Trick; }
    protected override object[] Cells(Item l) { return new object[] { l.Name, l.Saved.ToString("yyyy-MM-dd") }; }
    public override void ShowCounts() { SetCount(count, items.Count(l => l.Want), SaveStore.TrickLimit, "Tricks"); }
}

class MainForm : Form
{
    readonly Page[] pages;
    readonly Button[] tabs;
    readonly bool realGame;
    readonly string game;
    Func<string> undo;          // takes back the last Apply or Import, and says what it did
    Action release;             // lets go of what undo was keeping

    public MainForm(string game, bool real)
    {
        realGame = real; this.game = game;
        SuspendLayout();
        Look.Window(this, "THUG Pro Content Manager");
        ClientSize = new Size(860, 720);
        MinimumSize = new Size(760, 460);

        string save = Path.Combine(game, "Save");
        var skaters = new SavePage(save, Kind.Skater, "Skaters", SaveStore.SkaterLimit);
        var parks = new SavePage(save, Kind.Park, "Parks", SaveStore.ParkLimit);
        skaters.Other = parks; parks.Other = skaters;
        pages = new Page[] { new LevelPage(Path.Combine(game, "User")), skaters, parks, new TrickPage(save) };
        var bar = Look.Bar(DockStyle.Top);
        bar.Padding = new Padding(8, 8, 8, 0);
        tabs = pages.Select((p, i) => Look.MakeButton(p.Title, (s, e) => Open(i))).ToArray();
        bar.Controls.AddRange(tabs);
        var menu = new ContextMenuStrip { BackColor = Look.Field, ForeColor = Look.Txt, ShowImageMargin = false };
        menu.Items.Add("Archives or files...", null, (s, e) => PickFiles());
        menu.Items.Add("Folders...", null, (s, e) => Import(FolderPicker.Pick(Handle, "Pick one or more folders to import from")));
        Button import = null;
        import = Look.MakeButton("Import \u25BE", (s, e) => menu.Show(import, 0, import.Height));
        import.Margin = new Padding(24, 3, 3, 3);
        bar.Controls.Add(import);
        var where = Look.MakeButton("Game folder...", (s, e) => ChangeGame());
        new ToolTip().SetToolTip(where, "Now using " + game + "\nClick to pick another THUGPro.exe");
        bar.Controls.Add(where);
        AllowDrop = true;
        DragEnter += (s, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
        DragDrop += (s, e) =>
        {
            var paths = (string[])e.Data.GetData(DataFormats.FileDrop);
            BeginInvoke((Action)(() => { Activate(); Import(paths); }));        // Explorer waits until this returns
        };
        foreach (var p in pages) { p.Changed = ShowState; p.ApplyAll = Apply; p.UndoAll = Undo; p.Delete = Delete; Controls.Add(p); }
        Controls.Add(bar);
        ResumeLayout();
        PerformLayout();
        Open(0);
        ShowState();
        Activated += (s, e) => { foreach (var p in pages) p.Reload(true); };
    }

    static string Tally(Page p)
    {
        return string.Join(", ", new[] { p.TurnOn > 0 ? p.TurnOn + " on" : null, p.TurnOff > 0 ? p.TurnOff + " off" : null }.Where(x => x != null));
    }

    string Tallies() { return string.Join("; ", pages.Where(p => Tally(p) != "").Select(p => p.Title + ": " + Tally(p))); }

    // The same on every tab, as Apply and Undo cover them all. A tab with changes waiting has a * on it.
    void ShowState() { ShowState(null); }

    void ShowState(string done)
    {
        string t = Tallies();
        for (int i = 0; i < pages.Length; i++)
        {
            pages[i].ShowCounts();
            pages[i].ShowState(done ?? (t == "" ? "No changes to apply." : "To apply - " + t + "."), t != "", undo != null);
            tabs[i].Text = pages[i].Title + (Tally(pages[i]) == "" ? "" : " *");
        }
    }

    void SetUndo(Func<string> how, Action letGo)
    {
        var old = release;
        undo = how; release = letGo;
        if (old != null) try { old(); } catch (Exception) { }       // what couldn't go stays in its folder
    }

    protected override void OnFormClosed(FormClosedEventArgs e) { SetUndo(null, null); base.OnFormClosed(e); }

    public string Next;         // the folder to open again with, when the user picked another

    void ChangeGame()
    {
        string dir = PickGame(this, game);
        if (dir == null || dir.Equals(Path.GetFullPath(game).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return;
        if ((Tallies() != "" || undo != null) && MessageBox.Show(this, "Switch to the THUG Pro in this folder?\n" + dir +
            "\n\nTicks you haven't applied will be forgotten, and Undo last won't work for what you did here.", Text,
            MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        Next = dir;
        Close();
    }

    // Asks for THUGPro.exe, remembers its folder and returns it. Null when the user changed their mind.
    static string PickGame(IWin32Window owner, string start)
    {
        const string title = "THUG Pro Content Manager";
        using (var d = new OpenFileDialog { Title = "Pick THUGPro.exe in the folder THUG Pro is installed in", Filter = "THUG Pro|THUGPro*.exe|Programs|*.exe" })
        {
            if (Directory.Exists(start)) d.InitialDirectory = start;
            while (d.ShowDialog(owner) == DialogResult.OK)
            {
                string dir = Path.GetDirectoryName(d.FileName);
                if (!Install.Valid(dir))
                {
                    MessageBox.Show(owner, "THUG Pro isn't in this folder:\n" + dir + "\n\nPick the THUGPro.exe that starts your game.", title);
                    continue;
                }
                if (!Install.CanWrite(dir))
                    MessageBox.Show(owner, "Windows doesn't let this app change files in this folder:\n" + dir +
                        "\n\nYou can look around, but to change anything, close the app, right-click it and choose \"Run as administrator\".", title);
                Remembered = dir;
                return dir;
            }
        }
        return null;
    }

    const string Settings = @"Software\THUG Pro Content Manager";

    // The folder the user picked; null for the usual one
    static string Remembered
    {
        get { using (var k = Registry.CurrentUser.OpenSubKey(Settings)) return k == null ? null : k.GetValue("Game") as string; }
        set
        {
            if (value.Equals(Install.Usual, StringComparison.OrdinalIgnoreCase)) Registry.CurrentUser.DeleteSubKeyTree(Settings, false);
            else using (var k = Registry.CurrentUser.CreateSubKey(Settings)) k.SetValue("Game", value);
        }
    }

    bool GameClosed()
    {
        if (!realGame || !new[] { "THUGPro", "THUGProLauncher" }.Any(n => Process.GetProcessesByName(n).Length > 0)) return true;
        Say("Close THUG Pro first, then try again. Nothing was changed.");
        return false;
    }

    void Say(string t) { MessageBox.Show(this, t, Text, MessageBoxButtons.OK, MessageBoxIcon.Information); }

    // Every tab's changes, all or nothing
    void Apply()
    {
        if (!GameClosed()) return;
        try
        {
            foreach (var p in pages) p.Reload(true);       // in case files changed while the window was open
            var moves = new List<Move>();
            for (int i = 0; i < pages.Length; i++)
                try { moves.AddRange(pages[i].Plan()); }
                catch (ManagerError e) { Open(i); Say(pages[i].Title + ": " + e.Message + "\n\nNothing was moved."); return; }
            if (moves.Count == 0) return;
            var broken = pages.SelectMany(p => p.Broken).ToList();
            if (broken.Count > 0 && MessageBox.Show(this, "These levels have files missing and probably won't load:\n\n" +
                string.Join("\n", broken.Take(15).Select(l => l.Name + "  (" + string.Join(", ", l.Missing) + ")")) +
                "\n\nTurn them on anyway?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            string t = Tallies();
            Store.Run(moves);
            SetUndo(() => { Store.Run(Store.Reverse(moves)); return "The last Apply was undone."; }, null);
            foreach (var p in pages) p.Restart();
            ShowState("Done - " + t + ".");
        }
        catch (Exception e) { Say(e.Message); foreach (var p in pages) p.Reload(false); }
    }

    void Delete(Page p)
    {
        if (!GameClosed()) return;
        try
        {
            var r = p.PlanDelete();
            int n = r.Items.Count;
            string what = p.Title.ToLowerInvariant();
            if (n == 1) what = what.TrimEnd('s');
            var names = r.Items.Take(15).Select(l => l.Name + (l.Active ? "" : "  (in " + l.Folder + ")"));
            if (MessageBox.Show(this, "Are you sure you want to delete " + (n == 1 ? "this " : "these " + n + " ") + what + "?\n\n" +
                string.Join("\n", names) + (n > 15 ? "\nand " + (n - 15) + " more" : "") +
                "\n\nYou can get " + (n == 1 ? "it" : "them") + " back from the Recycle Bin, but not with Undo last." +
                (p.Holds(Kind.Level) ? " Sounds and models stay, because other levels may use them." : ""),
                "Delete " + what, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            if (!GameClosed()) return;
            SetUndo(null, null);        // it may be about files that are gone now
            Store.Delete(r, Handle);
            p.Reload(false);
            ShowState("Deleted " + n + " " + what + ". " + (n == 1 ? "It's" : "They're") + " in the Recycle Bin.");
        }
        catch (Exception e) { Say(e.Message); foreach (var x in pages) x.Reload(false); }
    }

    void PickFiles()
    {
        using (var d = new OpenFileDialog { Multiselect = true, Title = "Pick one or more files to import",
            Filter = "Archives, levels, skaters, parks and tricks|*.zip;*.rar;*.7z;*.level.json;*.level.dat;*.ska;*.prk;*.cat|All files|*.*" })
            if (d.ShowDialog(this) == DialogResult.OK) Import(d.FileNames);
    }

    void Import(string[] paths)
    {
        if (paths.Length == 0) return;
        try
        {
            var job = new Job();
            using (var importer = new Importer(game, job))
            {
                List<Found> found = null;
                if (!WorkForm.Run(this, "Import", job, () => found = importer.Find(paths))) return;
                if (found.Count == 0)
                {
                    Say("No levels, skaters, parks or tricks were found there." + (importer.Notes.Count > 0 ? "\n\n" + string.Join("\n", importer.Notes.Take(8)) : ""));
                    return;
                }
                using (var pick = new ImportForm(found, importer.Notes, pages.SelectMany(p => p.FolderNames).Distinct(StringComparer.OrdinalIgnoreCase).ToArray()))
                {
                    Added added = null;
                    while (added == null)
                    {
                        if (pick.ShowDialog(this) != DialogResult.OK) return;
                        if (!GameClosed()) continue;
                        try { if (!WorkForm.Run(this, "Import", job, () => added = importer.Copy(pick.Chosen, pick.Folder))) return; }
                        catch (ManagerError e) { Say(e.Message); }
                    }
                    Imported(pick.Chosen, added);
                }
            }
        }
        catch (Exception e) { Say(e.Message); foreach (var p in pages) p.Reload(false); }
    }

    void Imported(List<Found> chosen, Added added)
    {
        SetUndo(() =>
        {
            int kept = added.Remove();
            return "The import was undone." + (kept > 0 ? " " + kept + " files were left, because they have changed since." : "");
        }, () => added.Release(Handle));
        int first = -1;
        for (int i = 0; i < pages.Length; i++)
        {
            var ids = chosen.Where(f => pages[i].Holds(f.Item.Kind)).Select(f => f.Item.Id).ToList();
            pages[i].ShowImported(ids);
            if (ids.Count > 0 && first < 0) first = i;
        }
        Open(first);
        int fresh = chosen.Count - added.Replaced;
        ShowState((added.Replaced > 0 ? "Replaced " + added.Replaced + ". " : "") +
            (fresh > 0 ? "Imported " + fresh + ", turned off for now. Tick what you want in the game, then Apply. " : "") +
            (added.OldSounds > 0 ? added.OldSounds + " sound or model files differ from yours and were left as they are." : ""));
    }

    void Undo()
    {
        if (undo == null || !GameClosed()) return;
        try
        {
            string did = undo();
            undo = null; release = null;
            foreach (var p in pages) p.Restart();
            ShowState(did);
        }
        catch (Exception e) { Say(e.Message); foreach (var p in pages) p.Reload(false); }
    }

    void Open(int n)
    {
        for (int i = 0; i < pages.Length; i++)
        {
            pages[i].Visible = i == n;
            tabs[i].BackColor = i == n ? Look.Accent : Look.Field;
        }
        pages[n].FocusList();
    }

    protected override void OnShown(EventArgs e) { base.OnShown(e); pages[0].FocusList(); }

    [STAThread]
    static void Main(string[] a)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        bool real = a.Length == 0;      // a folder can be given to try the program on a copy
        string game = real ? Remembered ?? Install.Usual : a[0];
        if (!Install.Valid(game))
        {
            if (MessageBox.Show("THUG Pro isn't in this folder:\n" + game + "\n\nClick OK, then pick THUGPro.exe where you installed it.",
                "THUG Pro Content Manager", MessageBoxButtons.OKCancel) != DialogResult.OK) return;
            game = PickGame(null, null);
            real = true;
        }
        while (game != null)
        {
            var f = new MainForm(game, real);
            Application.Run(f);
            game = f.Next;
            real = true;
        }
    }
}
