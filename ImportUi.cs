using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// Shows what a background job is doing, with a way to stop it
class WorkForm : Form
{
    // Returns false when it was cancelled. Anything else that went wrong is thrown here.
    public static bool Run(Form owner, string title, Job job, Action work)
    {
        Exception failed = null;
        bool done = false;
        using (var f = new WorkForm(title, job, () => done))
        {
            var t = new Thread(() => { try { work(); } catch (Exception e) { failed = e; } done = true; }) { IsBackground = true };
            t.Start();
            if (!t.Join(300)) f.ShowDialog(owner);      // no window for something quick
            t.Join();
        }
        if (failed is OperationCanceledException) return false;
        if (failed is ManagerError) throw failed;
        if (failed != null) throw new ManagerError(failed.Message);
        return true;
    }

    WorkForm(string title, Job job, Func<bool> done)
    {
        Look.Window(this, title);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        ControlBox = false; ShowInTaskbar = false;
        ClientSize = new Size(460, 120);
        var text = new Label { AutoEllipsis = true, Location = new Point(14, 14), Size = new Size(432, 22) };
        var bar = new ProgressBar { Style = ProgressBarStyle.Marquee, Location = new Point(16, 44), Size = new Size(428, 14) };
        var stop = Look.MakeButton("Cancel", null);
        stop.Location = new Point(16, 72);
        stop.Click += (s, e) => { job.Cancel = true; stop.Enabled = false; };
        Controls.Add(text); Controls.Add(bar); Controls.Add(stop);
        var timer = new System.Windows.Forms.Timer { Interval = 80 };
        timer.Tick += (s, e) => { text.Text = job.Cancel ? "Stopping..." : job.Text; if (done()) { timer.Stop(); Close(); } };
        Shown += (s, e) => timer.Start();
        Disposed += (s, e) => timer.Dispose();
    }
}

// What was found, to pick from
class ImportForm : Form
{
    readonly List<Found> found;
    readonly DataGridView grid;
    readonly Label count = new Label();
    readonly ComboBox folder = new ComboBox();
    readonly Button ok;

    public List<Found> Chosen { get { return found.Where(f => f.Want).ToList(); } }
    public string Folder { get { return folder.Text; } }

    public ImportForm(List<Found> found, List<string> notes, string[] folders)
    {
        this.found = found;
        Look.Window(this, "Import");
        ClientSize = new Size(820, 560);
        MinimumSize = new Size(640, 360);
        ShowInTaskbar = false; MinimizeBox = false;

        var top = Look.Bar(DockStyle.Top);
        top.Controls.Add(Look.MakeButton("Tick all new", (s, e) => SetAll(true)));
        top.Controls.Add(Look.MakeButton("Untick all", (s, e) => SetAll(false)));
        count.AutoSize = true; count.Margin = new Padding(12, 9, 3, 0); count.ForeColor = Look.Dim;
        top.Controls.Add(count);

        var bottom = Look.Bar(DockStyle.Bottom);
        bottom.Controls.Add(Look.Caption("Put them in folder:"));
        folder.Width = 190; Look.Dress(folder);
        folder.Items.AddRange(folders); folder.Text = Store.DefaultFolder;
        bottom.Controls.Add(folder);
        ok = Look.MakeButton("Import", (s, e) => { DialogResult = DialogResult.OK; });
        bottom.Controls.Add(ok);
        bottom.Controls.Add(Look.MakeButton("Cancel", (s, e) => { DialogResult = DialogResult.Cancel; }));

        var info = Look.Bar(DockStyle.Bottom);
        var text = new Label { AutoSize = true, ForeColor = Look.Dim, Margin = new Padding(3, 4, 3, 2) };
        text.Text = "New items start turned off, so they can't push you over a limit. Replaced levels stay on or off, as they were. The files you import from stay where they are.";
        info.Controls.Add(text);
        Label more = null;
        if (notes.Count > 0)
        {
            info.SetFlowBreak(text, true);
            more = new Label { AutoSize = true, ForeColor = Look.Full, Margin = new Padding(3, 4, 3, 2), Text = string.Join("\n", notes.Take(6)) + (notes.Count > 6 ? "\n..." : "") };
            info.Controls.Add(more);
        }
        info.Resize += (s, e) => { text.MaximumSize = new Size(info.ClientSize.Width - 24, 0); if (more != null) more.MaximumSize = text.MaximumSize; };

        grid = Look.MakeGrid(new[] { "Name|34", "Type|11", "From|32", "Status|28" });
        foreach (var f in found)
        {
            int i = grid.Rows.Add(f.Want, f.Item.Name, f.Item.Kind.ToString(), f.From, f.Status);
            grid.Rows[i].Tag = f;
            string tip = f.Item.Files.Count > 0 ? System.IO.Path.GetFileName(f.Item.Files[0]) : "";
            if (f.Item.Missing.Count > 0) tip = "Missing: " + string.Join(", ", f.Item.Missing);
            if (f.Why != "") tip = f.Why;
            foreach (DataGridViewCell c in grid.Rows[i].Cells) c.ToolTipText = tip;
        }
        Look.OnTick(grid, Toggle);

        Controls.Add(grid); Controls.Add(info); Controls.Add(bottom); Controls.Add(top);
        CancelButton = null;
        KeyPreview = true;
        KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) DialogResult = DialogResult.Cancel; };
        Shown += (s, e) => { grid.ClearSelection(); grid.Focus(); AskReplace(); };
        Colour();
    }

    // One question for all of them. It only ticks them, so single ones can still be left out.
    bool asked;
    void AskReplace()
    {
        var same = found.Where(f => f.Replaces).ToList();
        if (asked || same.Count == 0) return;
        asked = true;
        Refresh();
        bool one = same.Count == 1;
        var answer = MessageBox.Show(this, (one ? "You already have this level, but this version is different:" : "You already have these " + same.Count + " levels, but these versions are different:") +
            "\n\n" + string.Join("\n", same.Take(15).Select(f => f.Item.Name)) + (same.Count > 15 ? "\nand " + (same.Count - 15) + " more" : "") +
            "\n\nReplace " + (one ? "yours" : "all of yours") + "? You can still change this in the list, and nothing happens until you click Import.\n\n" +
            "The old " + (one ? "version goes" : "versions go") + " to the Recycle Bin when you close the app or make another change. Until then, Undo last can bring " + (one ? "it" : "them") + " back.",
            one ? "Replace level" : "Replace levels", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
        foreach (var f in same) f.Want = answer == DialogResult.Yes;
        Colour();
    }

    void Toggle(DataGridViewRow[] rows)
    {
        var can = rows.Select(r => (Found)r.Tag).Where(f => f.CanImport).ToList();
        if (can.Count == 0) return;
        bool to = !can.All(f => f.Want);
        foreach (var f in can) f.Want = to;
        Colour();
    }

    void SetAll(bool to)
    {
        foreach (var f in found) f.Want = to && (f.State == State.New || f.State == State.Repair || f.Want);
        Colour();
    }

    void Colour()
    {
        foreach (DataGridViewRow r in grid.Rows)
        {
            var f = (Found)r.Tag;
            r.Cells[0].Value = f.Want;
            r.Cells[4].Value = f.Status;
            r.DefaultCellStyle.ForeColor = r.DefaultCellStyle.SelectionForeColor = f.Want ? Look.Txt : Look.Dim;
            var c = f.State == State.Incomplete ? Look.Bad : f.State == State.Different || f.State == State.Clash ? Look.Full : f.Want ? Look.Txt : Look.Dim;
            r.Cells[4].Style.ForeColor = r.Cells[4].Style.SelectionForeColor = c;
        }
        int n = Chosen.Count, have = found.Count(f => f.State == State.Have);
        count.Text = "Found " + found.Count + ", " + n + " ticked" + (have > 0 ? ". You already have " + have + "." : ".");
        ok.Enabled = n > 0;
        ok.BackColor = n > 0 ? Look.Accent : Look.Field;
    }
}

// Windows' own folder picker, which can pick several. The one that comes with Windows Forms can't.
static class FolderPicker
{
    public static string[] Pick(IntPtr owner, string title)
    {
        var d = (IFileOpenDialog)new FileOpenDialog();
        try
        {
            uint o;
            d.GetOptions(out o);
            d.SetOptions(o | 0x20 | 0x40 | 0x200);      // folders, on disk, several
            d.SetTitle(title);
            if (d.Show(owner) != 0) return new string[0];
            IShellItemArray all;
            uint n;
            d.GetResults(out all);
            all.GetCount(out n);
            var paths = new string[n];
            for (uint i = 0; i < n; i++)
            {
                IShellItem item;
                all.GetItemAt(i, out item);
                item.GetDisplayName(0x80058000, out paths[i]);
            }
            return paths;
        }
        finally { Marshal.ReleaseComObject(d); }
    }

    [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")] class FileOpenDialog { }

    // These have to list every function of the real interfaces, in order.
    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem
    {
        void BindToHandler(IntPtr bc, ref Guid id, ref Guid iid, out IntPtr o);
        void GetParent(out IShellItem parent);
        void GetDisplayName(uint kind, [MarshalAs(UnmanagedType.LPWStr)] out string name);
    }

    [ComImport, Guid("b63ea76d-1f85-456f-a19c-48159efa858b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemArray
    {
        void BindToHandler(IntPtr bc, ref Guid id, ref Guid iid, out IntPtr o);
        void GetPropertyStore(int flags, ref Guid iid, out IntPtr o);
        void GetPropertyDescriptionList(IntPtr key, ref Guid iid, out IntPtr o);
        void GetAttributes(int flags, uint mask, out uint attributes);
        void GetCount(out uint n);
        void GetItemAt(uint i, out IShellItem item);
    }

    [ComImport, Guid("d57c7288-d4ad-4768-be02-9d969532d960"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileOpenDialog
    {
        [PreserveSig] int Show(IntPtr owner);
        void SetFileTypes(uint n, IntPtr types);
        void SetFileTypeIndex(uint i);
        void GetFileTypeIndex(out uint i);
        void Advise(IntPtr events, out uint cookie);
        void Unadvise(uint cookie);
        void SetOptions(uint options);
        void GetOptions(out uint options);
        void SetDefaultFolder(IShellItem item);
        void SetFolder(IShellItem item);
        void GetFolder(out IShellItem item);
        void GetCurrentSelection(out IShellItem item);
        void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
        void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
        void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
        void GetResult(out IShellItem item);
        void AddPlace(IShellItem item, int where);
        void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string ext);
        void Close(int result);
        void SetClientGuid(ref Guid id);
        void ClearClientData();
        void SetFilter(IntPtr filter);
        void GetResults(out IShellItemArray items);
        void GetSelectedItems(out IShellItemArray items);
    }
}
