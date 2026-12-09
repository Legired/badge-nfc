using System.Text;

// « Badges enregistrés » : the local record (badges.csv), without the server. Search by name, names, code, UID
// or date; columns sorted by a click; « Refaire un badge avec ce code » gives the code back to the main window.
sealed class BadgesForm : Form
{
    public Registre.Entry? Chosen { get; private set; }

    readonly string setting;
    readonly TextBox search = new() { Width = 300 };
    readonly ListView list = new() { View = View.Details, FullRowSelect = true, GridLines = true, Dock = DockStyle.Fill, MultiSelect = false, HideSelection = false };
    readonly Label where = new() { AutoSize = true, ForeColor = SystemColors.GrayText };
    readonly Button remake = new() { Text = L.T("rf.remake"), AutoSize = true, Enabled = false };
    readonly Button export = new() { Text = L.T("rf.export"), AutoSize = true };
    readonly Button reload = new() { Text = L.T("rf.reload"), AutoSize = true };
    List<Registre.Entry> all = new();
    int sortCol;
    bool sortDesc = true;

    static string[] Cols => L.T("rf.col").Split('|');
    static readonly int[] Widths = { 130, 120, 175, 95, 85, 75, 220, 110 };

    public BadgesForm(string setting, bool sample = false)
    {
        this.setting = setting;
        Font = L.UiFont(Font);
        Text = L.T("rf.title");
        Width = 1040;
        Height = 560;
        StartPosition = FormStartPosition.CenterParent;
        for (var i = 0; i < Cols.Length; i++)
            list.Columns.Add(Cols[i], Widths[i]);

        var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6), WrapContents = false };
        top.Controls.Add(new Label { Text = L.T("rf.search"), AutoSize = true, Margin = new Padding(3, 8, 3, 3) });
        top.Controls.Add(search);
        top.Controls.Add(new Label { Text = L.T("rf.searchhint"), AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(3, 8, 3, 3) });
        top.Controls.Add(reload);
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(6), FlowDirection = FlowDirection.TopDown, WrapContents = false };
        var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        buttons.Controls.Add(remake);
        buttons.Controls.Add(export);
        bottom.Controls.Add(buttons);
        bottom.Controls.Add(where);
        Controls.Add(list);
        Controls.Add(top);
        Controls.Add(bottom);

        search.TextChanged += (_, _) => Fill();
        reload.Click += (_, _) => Load2();
        list.ColumnClick += (_, e) =>
        {
            sortDesc = e.Column == sortCol ? !sortDesc : false;
            sortCol = e.Column;
            Fill();
        };
        list.SelectedIndexChanged += (_, _) => remake.Enabled = list.SelectedItems.Count == 1;
        list.DoubleClick += (_, _) => Remake();
        remake.Click += (_, _) => Remake();
        export.Click += (_, _) => Export();
        if (sample)
        {
            // pictures of the translations: two made-up lines, no file read
            all = new()
            {
                new("2026-12-09 12:00:15", "51234567890123456789", "04A1B2C3", "écrit", "12", "ALEX (Initial D Zero)", "BORNE-1", "Alex"),
                new("2026-12-09 12:10:02", "00000000000071000003", "71000003", "identifiant", "13", "", "BORNE-2", ""),
            };
            where.Text = L.T("rf.count", all.Count, "badges.csv (2)");
            Fill();
            return;
        }
        Load2();
    }

    // The type, kept in French in the file, shown in the window's language
    static string TypeText(string t) =>
        t.StartsWith("écrit", StringComparison.Ordinal) ? L.T("type.écrit") + t[5..] :
        t.StartsWith("identifiant", StringComparison.Ordinal) ? L.T("type.identifiant") + t[11..] : t;

    void Load2()
    {
        all = Registre.All(setting, out var w);
        where.Text = L.T("rf.count", all.Count, w);
        Fill();
    }

    static string Col(Registre.Entry e, int i) => i switch
    {
        0 => e.Date, 1 => e.Proprietaire, 2 => e.Code, 3 => e.Uid, 4 => TypeText(e.Type), 5 => e.Compte, 6 => e.Pseudos, _ => e.Poste,
    };

    void Fill()
    {
        var q = search.Text.Trim();
        var digits = new string(q.Where(char.IsAsciiDigit).ToArray());
        IEnumerable<Registre.Entry> rows = all.Where(e => q.Length == 0
            || Enumerable.Range(0, Cols.Length).Any(i => Col(e, i).Contains(q, StringComparison.OrdinalIgnoreCase))
            || (digits.Length >= 4 && digits.Length == q.Replace(" ", "").Replace("-", "").Length && e.Code.Contains(digits)));
        rows = sortCol == 5
            ? rows.OrderBy(e => int.TryParse(e.Compte, out var n) ? n : -1)
            : rows.OrderBy(e => Col(e, sortCol), StringComparer.OrdinalIgnoreCase);
        if (sortDesc)
            rows = rows.Reverse();
        list.BeginUpdate();
        list.Items.Clear();
        foreach (var e in rows)
        {
            var it = new ListViewItem(Col(e, 0)) { Tag = e };
            for (var i = 1; i < Cols.Length; i++)
                it.SubItems.Add(Col(e, i));
            list.Items.Add(it);
        }
        list.EndUpdate();
        remake.Enabled = false;
    }

    void Remake()
    {
        if (list.SelectedItems.Count != 1 || list.SelectedItems[0].Tag is not Registre.Entry e)
            return;
        if (e.Code.Length != 20)
        {
            MessageBox.Show(this, L.T("rf.nocode"), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (e.Type.StartsWith("identifiant", StringComparison.Ordinal) &&
            MessageBox.Show(this, L.T("rf.idq", e.Uid), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
        Chosen = e;
        DialogResult = DialogResult.OK;
        Close();
    }

    void Export()
    {
        using var d = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = "badges-" + DateTime.Now.ToString("yyyyMMdd") + ".csv" };
        if (d.ShowDialog(this) != DialogResult.OK)
            return;
        try
        {
            var sb = new StringBuilder("date;code;uid;type;compte;pseudos;poste;proprietaire\r\n");
            foreach (var e in all.OrderBy(x => x.Date, StringComparer.Ordinal))
                sb.Append(string.Join(";", new[] { e.Date, e.Code, e.Uid, e.Type, e.Compte, e.Pseudos, e.Poste, e.Proprietaire }
                    .Select(s => s.IndexOfAny(new[] { ';', '"' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s))).Append("\r\n");
            File.WriteAllText(d.FileName, sb.ToString(), new UTF8Encoding(true));
            MessageBox.Show(this, L.T("rf.exported", all.Count, d.FileName), Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, L.T("rf.exportfail", ex.Message), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
