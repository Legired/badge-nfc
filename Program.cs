// Badge NFC: prepares a blank NFC badge for the cabinets.
//   1. put the badge on a PC/SC reader (ACR122U, …) and « Lire le badge » (Read badge)
//   2. « Trouver un code libre » (Find a free code): a random 20-digit access code that the server (Aimedb)
//      has not given to any card yet
//   3. « Écrire le badge » (Write badge): a MIFARE Classic receives the code in its sector 0 and the Aime key,
//      like a real Aime card; then the code is registered on the server (a new account)
// A badge that cannot be written (NTAG, FeliCa, unknown keys): its identifier already gives a code, the one
// the emulators' readers read; « Enregistrer l'identifiant » (Register the ID) creates it on the server.
// « Réinitialiser le badge » (Reset badge): a badge written by Badge NFC (or an Aime) goes back to blank
// (sector 0 with the factory key); the account stays on the server.
// Texts in ten languages (Lang.cs), LANGUE= in BadgeNfc.ini, the « Langue » (Language) list in the window.
// BadgeNfc.exe --captures <folder>: one picture of the window per language (to check the translations).

using System.Text;

ApplicationConfiguration.Initialize();
var cli = Environment.GetCommandLineArgs();
if (cli.Length >= 3 && cli[1] == "--captures")
{
    MainForm.Captures(cli[2]);
    return;
}
Application.Run(new MainForm());

sealed class Settings
{
    public string Host = "127.0.0.1";
    public int Port = 22345;
    public int Web = 8088;
    public string Key = "Copyright(C)SEGA";
    public string Prefix = "5";
    public string Reader = "";
    public bool Register = true;
    public string Registre = "";  // badges.csv: empty = next to the program; a folder or a .csv (e.g. a share)
    public string Langue = "";    // fr, en, de, es, it, pt, nl, pl, zh, ja; empty = Windows' language

    static string PathName => Path.Combine(AppContext.BaseDirectory, "BadgeNfc.ini");

    public static Settings Load()
    {
        var s = new Settings();
        if (!File.Exists(PathName))
            return s;
        foreach (var line in File.ReadAllLines(PathName))
        {
            var i = line.IndexOf('=');
            if (i <= 0 || line.TrimStart().StartsWith(';'))
                continue;
            var k = line[..i].Trim().ToUpperInvariant();
            var v = line[(i + 1)..].Trim();
            switch (k)
            {
                case "SERVEUR": s.Host = v; break;
                case "PORT": if (int.TryParse(v, out var p)) s.Port = p; break;
                case "WEB": if (int.TryParse(v, out var w)) s.Web = w; break;
                case "CLE": s.Key = v; break;
                case "PREFIXE": s.Prefix = v; break;
                case "LECTEUR": s.Reader = v; break;
                case "ENREGISTRER": s.Register = v != "0"; break;
                case "REGISTRE": s.Registre = v; break;
                case "LANGUE": s.Langue = v; break;
            }
        }
        return s;
    }

    public void Save()
    {
        try
        {
            File.WriteAllText(PathName,
                "; Badge NFC\r\n" +
                "SERVEUR=" + Host + "\r\nPORT=" + Port + "\r\nWEB=" + Web + "\r\nCLE=" + Key + "\r\nPREFIXE=" + Prefix +
                "\r\nLECTEUR=" + Reader + "\r\nENREGISTRER=" + (Register ? "1" : "0") +
                "\r\n; REGISTRE : dossier (ou fichier .csv) du registre des badges ; vide = à côté du programme\r\nREGISTRE=" + Registre +
                "\r\n; LANGUE : fr en de es it pt nl pl zh ja ; vide = langue de Windows\r\nLANGUE=" + Langue + "\r\n", Encoding.UTF8);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

sealed class MainForm : Form
{
    readonly Settings cfg = Settings.Load();
    readonly TextBox host = new() { Width = 140 };
    readonly NumericUpDown port = new() { Minimum = 1, Maximum = 65535, Width = 70 };
    readonly TextBox key = new() { Width = 160 };
    readonly TextBox prefix = new() { Width = 60, MaxLength = 8 };
    readonly ComboBox reader = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
    readonly ComboBox lang = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
    readonly Label badge = new() { AutoSize = true };
    readonly TextBox code = new() { Width = 230, MaxLength = 29, Font = new Font(FontFamily.GenericMonospace, 11) };
    readonly CheckBox register = new() { AutoSize = true };
    readonly Button read = new() { AutoSize = true };
    readonly Button find = new() { AutoSize = true };
    readonly Button burn = new() { AutoSize = true, Enabled = false };
    readonly Button check = new() { AutoSize = true };
    readonly Button useId = new() { AutoSize = true, Enabled = false };
    readonly Button wipe = new() { AutoSize = true, Enabled = false };
    readonly TextBox owner = new() { Width = 230, MaxLength = 80 };
    readonly Button records = new() { AutoSize = true };
    readonly TextBox log = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill };
    readonly Label lServer = new() { AutoSize = true }, lPort = new() { AutoSize = true }, lKey = new() { AutoSize = true },
        lReader = new() { AutoSize = true }, lLang = new() { AutoSize = true }, lPrefix = new() { AutoSize = true },
        lCode = new() { AutoSize = true }, lHint = new() { AutoSize = true, ForeColor = SystemColors.GrayText },
        lOwner = new() { AutoSize = true }, lOwnerHint = new() { AutoSize = true, ForeColor = SystemColors.GrayText };
    readonly FlowLayoutPanel top = new() { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(8) };
    readonly Font baseFont, baseLog;

    string kind = "";       // vierge, aime, autre
    string existing = "";   // the code already on the badge
    string uidCode = "";    // the code its identifier gives
    string readUid = "";    // the badge last read
    string badgeUid = "";   // shown in the badge line

    readonly bool quiet;  // pictures only: no reader, no log, no settings written

    public MainForm(bool quiet = false)
    {
        this.quiet = quiet;
        L.Set(cfg.Langue);
        Width = 760;
        Height = 620;
        StartPosition = FormStartPosition.CenterScreen;
        baseFont = Font;
        baseLog = new Font(FontFamily.GenericMonospace, 9);
        host.Text = cfg.Host;
        port.Value = Math.Clamp(cfg.Port, 1, 65535);
        key.Text = cfg.Key;
        prefix.Text = cfg.Prefix;
        register.Checked = cfg.Register;
        foreach (var l in L.Langs)
            lang.Items.Add(l.Name);
        lang.SelectedIndex = L.Cur;

        var refresh = new Button { Text = "↻", Width = 30 };
        top.Controls.Add(Row(lServer, host, lPort, port, lKey, key));
        top.Controls.Add(Row(lReader, reader, refresh, read, lLang, lang));
        top.Controls.Add(Row(badge));
        top.Controls.Add(Row(lPrefix, prefix, find, lCode, code, check));
        top.Controls.Add(Row(lHint));
        top.Controls.Add(Row(lOwner, owner, lOwnerHint));
        top.Controls.Add(Row(register));
        top.Controls.Add(Row(burn, useId, wipe, records));
        Controls.Add(log);
        Controls.Add(top);
        ApplyTexts();

        refresh.Click += (_, _) => FillReaders();
        read.Click += (_, _) => Run(ReadBadge);
        find.Click += (_, _) => Run(FindCode);
        check.Click += (_, _) => Run(CheckCode);
        burn.Click += (_, _) => Run(Burn);
        useId.Click += (_, _) => Run(UseId);
        wipe.Click += (_, _) => Run(Wipe);
        code.TextChanged += (_, _) => burn.Enabled = Valid(Digits(code.Text));
        FormClosing += (_, _) => { if (!this.quiet) { Collect(); cfg.Save(); } };
        records.Click += (_, _) => ShowRecords();
        lang.SelectedIndexChanged += (_, _) =>
        {
            L.Set(L.Langs[lang.SelectedIndex].Code);
            cfg.Langue = L.Code;
            ApplyTexts();
        };
        if (quiet)
            return;
        FillReaders();
        Registre.Backup(cfg.Registre, Write);
        try
        {
            var n = Registre.ImportLog(cfg.Registre);
            if (n > 0)
                Write(L.T("reg.imported", n));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Write(L.T("reg.importfail", e.Message));
        }
        Write(L.T("start"));
    }

    // Every text of the window in the current language (and a font that shows it); the window widens if needed
    void ApplyTexts()
    {
        SuspendLayout();
        Font = L.UiFont(baseFont);
        log.Font = L.LogFont(baseLog);
        Text = L.T("title");
        lServer.Text = L.T("lbl.server");
        lPort.Text = L.T("lbl.port");
        lKey.Text = L.T("lbl.key");
        lReader.Text = L.T("lbl.reader");
        lLang.Text = L.T("lbl.lang");
        lPrefix.Text = L.T("lbl.prefix");
        lCode.Text = L.T("lbl.code");
        lHint.Text = L.T("hint.code");
        lOwner.Text = L.T("lbl.owner");
        lOwnerHint.Text = L.T("hint.owner");
        register.Text = L.T("chk.register");
        read.Text = L.T("btn.read");
        find.Text = L.T("btn.find");
        check.Text = L.T("btn.check");
        burn.Text = L.T("btn.burn");
        wipe.Text = L.T("btn.wipe");
        records.Text = L.T("btn.records");
        UpdateBadgeLine();
        UpdateUseId();
        ResumeLayout(true);
        var need = top.PreferredSize.Width + (Width - ClientSize.Width) + 8;
        if (Width < need)
            Width = Math.Min(need, Screen.FromControl(this).WorkingArea.Width);
    }

    void UpdateBadgeLine() => badge.Text = badgeUid.Length == 0 ? L.T("badge.none") : L.T("badge.state", badgeUid, L.T("kind." + kind));

    void UpdateUseId()
    {
        useId.Enabled = kind == "autre" && uidCode.Length == 20;
        useId.Text = useId.Enabled ? L.T("btn.useid.code", uidCode) : L.T("btn.useid");
    }

    void SetBadge(string uid, string k)
    {
        badgeUid = uid;
        kind = k;
        Invoke(UpdateBadgeLine);
    }

    // One picture of the window per language, for checking the translations (BadgeNfc.exe --captures <folder>)
    public static void Captures(string dir)
    {
        Directory.CreateDirectory(dir);
        foreach (var (codeL, _) in L.Langs)
        {
            using var f = new MainForm(true);
            f.lang.SelectedIndex = Array.FindIndex(L.Langs, l => l.Code == codeL);
            f.badgeUid = "04A1B2C3";
            f.kind = "autre";
            f.uidCode = "00000000000071000003";
            f.ApplyTexts();
            f.code.Text = "51234567890123456789";
            f.owner.Text = codeL == "zh" ? "王小明" : codeL == "ja" ? "山田太郎" : "Alex";
            f.log.AppendText("12:00:00 " + L.T("start") + "\r\n12:00:05 " + L.T("read.vierge") + "\r\n12:00:09 " +
                L.T("find.free", "51234567890123456789", "127.0.0.1") + "\r\n12:00:15 " + L.T("burn.ok", "04A1B2C3", "51234567890123456789") +
                "\r\n12:00:16 " + L.T("reg.ok", "51234567890123456789", 12) + "\r\n");
            f.StartPosition = FormStartPosition.Manual;
            f.Location = new Point(-4000, 0);
            f.Show();
            Application.DoEvents();
            using (var bmp = new Bitmap(f.Width, f.Height))
            {
                f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                bmp.Save(Path.Combine(dir, "fenetre-" + codeL + ".png"));
            }
            using (var r = new BadgesForm("", true))
            {
                r.StartPosition = FormStartPosition.Manual;
                r.Location = new Point(-4000, 0);
                r.Show();
                Application.DoEvents();
                using var bmp = new Bitmap(r.Width, r.Height);
                r.DrawToBitmap(bmp, new Rectangle(0, 0, r.Width, r.Height));
                bmp.Save(Path.Combine(dir, "badges-" + codeL + ".png"));
            }
            f.Close();
        }
    }

    void ShowRecords()
    {
        using var f = new BadgesForm(cfg.Registre);
        if (f.ShowDialog(this) == DialogResult.OK && f.Chosen is { } e)
        {
            code.Text = e.Code;
            if (owner.Text.Trim().Length == 0)
                owner.Text = e.Proprietaire;
            Write(L.T("rec.chosen", e.Code, e.Proprietaire.Length > 0 ? " (" + e.Proprietaire + ")" : ""));
            burn.Focus();
        }
    }

    static FlowLayoutPanel Row(params Control[] items)
    {
        var p = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 2) };
        foreach (var c in items)
        {
            c.Margin = new Padding(3, 6, 3, 3);
            p.Controls.Add(c);
        }
        return p;
    }

    static string Digits(string s) => new(s.Where(char.IsAsciiDigit).ToArray());

    static bool Valid(string s) => s.Length == 20 && s.All(char.IsAsciiDigit) && s != new string('0', 20);

    void FillReaders()
    {
        reader.Items.Clear();
        foreach (var r in Badge.Readers())
            reader.Items.Add(r);
        if (reader.Items.Count == 0)
        {
            Write(L.T("noreader"));
            return;
        }
        var i = 0;
        for (var k = 0; k < reader.Items.Count; k++)
            if (cfg.Reader.Length > 0 && reader.Items[k]!.ToString()!.Contains(cfg.Reader, StringComparison.OrdinalIgnoreCase))
                i = k;
        reader.SelectedIndex = i;
    }

    void Collect()
    {
        cfg.Host = host.Text.Trim();
        cfg.Port = (int)port.Value;
        cfg.Key = key.Text;
        cfg.Prefix = new string(prefix.Text.Where(char.IsAsciiDigit).ToArray());
        cfg.Reader = reader.SelectedItem?.ToString() ?? cfg.Reader;
        cfg.Register = register.Checked;
    }

    // The window's log, also kept in BadgeNfc.log next to the program (codes written, accounts created)
    void Write(string line)
    {
        log.AppendText(DateTime.Now.ToString("HH:mm:ss ") + line + "\r\n");
        try
        {
            File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "BadgeNfc.log"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + line + "\r\n", Encoding.UTF8);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    // Runs one step off the window's thread, the buttons greyed meanwhile
    async void Run(Func<IProgress<string>, string?> step)
    {
        Collect();
        var buttons = new[] { read, find, check, burn, useId, wipe };
        var was = buttons.Select(b => b.Enabled).ToArray();
        foreach (var b in buttons)
            b.Enabled = false;
        lang.Enabled = false;
        var progress = new Progress<string>(Write);
        string? error;
        try
        {
            error = await Task.Run(() => step(progress));
        }
        catch (Exception e)
        {
            error = e.Message;
        }
        for (var i = 0; i < buttons.Length; i++)
            buttons[i].Enabled = was[i];
        lang.Enabled = true;
        read.Enabled = find.Enabled = check.Enabled = true;
        burn.Enabled = Valid(Digits(code.Text));
        UpdateUseId();
        wipe.Enabled = kind.Length > 0;
        if (error != null)
        {
            Write("✗ " + error);
            MessageBox.Show(this, error, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    Aimedb Server() => new(cfg.Host, cfg.Port, cfg.Key);

    static readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(3) };

    // "compte n°X — pseudos : A (Initial D Zero), …": the names come from the server's /badge/ page;
    // a server without it gives only the number
    string Who(int userId, string c)
    {
        var who = L.T("who.account", userId);
        var names = Pseudos(c);
        return names == null ? who : who + (names.Length > 0 ? L.T("who.names", names) : L.T("who.nonames"));
    }

    // "A (compte), B (Initial D Zero)" from the server's /badge/ page; "" none; null page unavailable
    string? Pseudos(string c)
    {
        try
        {
            var json = http.GetStringAsync("http://" + cfg.Host + ":" + cfg.Web + "/badge/" + c).GetAwaiter().GetResult();
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            var root = doc.RootElement;
            var names = new List<string>();
            if (root.TryGetProperty("username", out var u) && u.GetString() is { Length: > 0 } un)
                names.Add(L.T("name.account", un));
            if (root.TryGetProperty("profiles", out var ps))
                foreach (var pr in ps.EnumerateArray())
                    names.Add(pr.GetProperty("name").GetString() + " (" + pr.GetProperty("game").GetString() + ")");
            return string.Join(", ", names);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException or KeyNotFoundException)
        {
            return null;
        }
    }

    // A line in the badge record (badges.csv), with the account and names when the server gives them.
    // The type stays « écrit » / « identifiant » in the file, whatever the language.
    void Record(string c, string uid, string type, IProgress<string> p)
    {
        var compte = lastUser > 0 ? lastUser.ToString() : "";
        if (compte.Length == 0)
        {
            try
            {
                var a = Server().Lookup(c);
                if (a.UserId > 0)
                    compte = a.UserId.ToString();
            }
            catch (Exception e) when (e is IOException or System.Net.Sockets.SocketException or AggregateException) { }
        }
        var names = compte.Length > 0 ? Pseudos(c) ?? "" : "";
        var who = ((string)Invoke(() => owner.Text)).Trim();
        p.Report(Registre.Add(cfg.Registre, new Registre.Entry(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), c, uid, type, compte, names, Environment.MachineName, who)));
    }

    string? ReadBadge(IProgress<string> p)
    {
        existing = uidCode = readUid = "";
        kind = "";
        if (cfg.Reader.Length == 0)
            return L.T("read.noreader");
        using var c = Badge.Open(cfg.Reader, out var why);
        if (c == null)
        {
            SetBadge("", "");
            return why;
        }
        uidCode = Badge.FromId(c.UidBytes);
        readUid = c.Uid;
        var k = Badge.Kind(c, out existing) ?? "autre";
        var text = k switch
        {
            "vierge" => L.T("read.vierge"),
            "aime" => existing.Length > 0 ? L.T("read.aime.code", existing) : L.T("read.aime"),
            _ => L.T("read.other", uidCode),
        };
        p.Report(L.T("badge.state", c.Uid, text));
        Badge.Beep(c);
        var shown = existing.Length > 0 ? existing : k == "autre" ? uidCode : "";
        if (shown.Length == 20)
        {
            try
            {
                var a = Server().Lookup(shown);
                p.Report(a.UserId > 0 ? L.T("srv.known", shown, Who(a.UserId, shown)) : L.T("srv.unknown", shown));
            }
            catch (Exception e) when (e is IOException or System.Net.Sockets.SocketException or AggregateException)
            {
                p.Report(L.T("srv.unreach", e.Message));
            }
        }
        SetBadge(c.Uid, k);
        Invoke(() =>
        {
            if (k == "aime" && existing.Length == 20 && !Valid(Digits(code.Text)))
                code.Text = existing;
        });
        return null;
    }

    string? FindCode(IProgress<string> p)
    {
        var pre = cfg.Prefix;
        if (pre.Length > 8)
            return L.T("find.long");
        if (pre.StartsWith('3') || pre.StartsWith("010"))
            p.Report(L.T("warn.prefix"));
        var db = Server();
        for (var i = 0; i < 25; i++)
        {
            var c = Badge.NewCode(pre);
            var a = db.Lookup(c);
            if (a.UserId <= 0)
            {
                p.Report(L.T("find.free", c, cfg.Host));
                Invoke(() => code.Text = c);
                return null;
            }
            p.Report(L.T("find.taken", c));
        }
        return L.T("find.none");
    }

    static void Warn(string c, IProgress<string> p)
    {
        if (c.StartsWith('3') || c.StartsWith("010"))
            p.Report(L.T("warn.code"));
    }

    string? CheckCode(IProgress<string> p)
    {
        var c = Digits((string)Invoke(() => code.Text));
        if (!Valid(c))
            return L.T("code.len", c.Length);
        Warn(c, p);
        var a = Server().Lookup(c);
        p.Report(a.UserId > 0 ? L.T("check.taken", c, Who(a.UserId, c)) : L.T("check.free", c));
        return null;
    }

    string? Burn(IProgress<string> p)
    {
        var c0 = Digits((string)Invoke(() => code.Text));
        if (!Valid(c0))
            return L.T("code.len", c0.Length);
        Warn(c0, p);
        // the badge is read again here, whatever an earlier « Lire le badge » found (or if it was never pressed):
        // the write never depends on a stale state
        p.Report(L.T("burn.reading"));
        using (var c = Badge.Open(cfg.Reader, out var why0))
        {
            if (c == null)
                return L.T("burn.noopen", why0);
            var k = Badge.Kind(c, out var onCard);
            readUid = c.Uid;
            uidCode = Badge.FromId(c.UidBytes);
            if (k == null)
            {
                existing = "";
                SetBadge(c.Uid, "autre");
                return L.T("burn.notwritable", uidCode);
            }
            existing = onCard;
            p.Report(k == "vierge" ? L.T("burn.state.vierge", c.Uid) : onCard.Length > 0 ? L.T("burn.state.aimecode", c.Uid, onCard) : L.T("burn.state.aime", c.Uid));
            SetBadge(c.Uid, k);
        }
        if (kind == "aime" && existing.Length == 20 && existing != c0)
        {
            var ok = (DialogResult)Invoke(() => MessageBox.Show(this, L.T("burn.replace", existing, c0), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question));
            if (ok != DialogResult.Yes)
                return null;
        }
        var db = Server();
        var a = db.Lookup(c0);
        if (a.UserId > 0 && c0 != existing)
        {
            var who = Who(a.UserId, c0);
            p.Report(L.T("burn.taken", c0, who));
            var same = (DialogResult)Invoke(() => MessageBox.Show(this, L.T("burn.takenq", c0, who), Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question));
            if (same != DialogResult.Yes)
                return null;
        }
        using (var c = Badge.Open(cfg.Reader, out var why))
        {
            if (c == null)
                return L.T("burn.gone", why);
            if (c.Uid != readUid)
                return L.T("changed.nowrite", c.Uid, readUid);
            p.Report(L.T("burn.writing", c0, kind == "aime" ? L.T("key.aime") : L.T("key.factory")));
            if (!Badge.Burn(c, c0, kind == "aime", out why))
                return L.T("burn.failed", why);
            Badge.Beep(c);
            p.Report(L.T("burn.ok", c.Uid, c0));
            existing = c0;
            SetBadge(c.Uid, "aime");
        }
        lastUser = 0;
        string? err = null;
        try
        {
            err = cfg.Register ? RegisterCode(db, c0, p) : null;
        }
        finally
        {
            // the badge carries the code now: noted even if the server failed
            Record(c0, readUid, "écrit", p);
        }
        return err;
    }

    // Sector 0 back to blank (factory key): only the badge changes, the server's account stays
    string? Wipe(IProgress<string> p)
    {
        if (kind.Length == 0 || readUid.Length == 0)
            return L.T("readfirst");
        if (kind == "autre")
            return L.T("wipe.nothing");
        var shown = existing.Length == 20 ? existing : "";
        var who = "";
        if (shown.Length > 0)
        {
            try
            {
                var a = Server().Lookup(shown);
                who = a.UserId > 0 ? L.T("wipe.srv", Who(a.UserId, shown)) : L.T("wipe.srvnone");
            }
            catch (Exception e) when (e is IOException or System.Net.Sockets.SocketException or AggregateException)
            {
                who = L.T("wipe.unreach", e.Message);
            }
            p.Report("Code " + shown + " — " + who);
        }
        var question = (shown.Length > 0 ? L.T("wipe.q.code", shown, who) : L.T("wipe.q.blank")) + L.T("wipe.q.tail");
        var ok = (DialogResult)Invoke(() => MessageBox.Show(this, question, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2));
        if (ok != DialogResult.Yes)
        {
            p.Report(L.T("wipe.cancel"));
            return null;
        }
        using var c = Badge.Open(cfg.Reader, out var why);
        if (c == null)
            return why;
        if (c.Uid != readUid)
            return L.T("changed.reread", c.Uid, readUid);
        p.Report(L.T("wipe.start", c.Uid));
        if (!Badge.Wipe(c, p.Report, out var deja, out why))
            return L.T("wipe.failed", why);
        Badge.Beep(c);
        p.Report(deja ? L.T("wipe.already") : shown.Length > 0 ? L.T("wipe.okcode", c.Uid, shown) : L.T("wipe.ok", c.Uid));
        existing = "";
        SetBadge(c.Uid, "vierge");
        return null;
    }

    // Only for a badge that cannot be written: its identifier's code becomes its account. A writable badge gets
    // its account from « Écrire le badge » (the code written), never two.
    string? UseId(IProgress<string> p)
    {
        if (uidCode.Length != 20)
            return L.T("readfirst");
        if (kind != "autre")
            return L.T("useid.writable");
        lastUser = 0;
        var err = RegisterCode(Server(), uidCode, p);
        if (lastUser > 0)
            Record(uidCode, readUid, "identifiant", p);
        return err;
    }

    int lastUser;  // the account RegisterCode found or created

    string? RegisterCode(Aimedb db, string c, IProgress<string> p)
    {
        var a = db.Lookup(c);
        if (a.UserId > 0)
        {
            lastUser = a.UserId;
            p.Report(L.T("reg.already", c, Who(a.UserId, c)));
            return null;
        }
        a = db.Register(c);
        if (a.UserId <= 0)
            return L.T("reg.refused", a.Status);
        lastUser = a.UserId;
        p.Report(L.T("reg.ok", c, a.UserId));
        return null;
    }
}
