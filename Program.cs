// Badge NFC : prépare un badge NFC vierge pour les bornes.
//   1. pose le badge sur un lecteur PC/SC (ACR122U, …) et « Lire le badge »
//   2. « Trouver un code libre » : un code d'accès de 20 chiffres tiré au hasard, que le serveur (Aimedb)
//      n'a encore donné à aucune carte
//   3. « Écrire le badge » : un MIFARE Classic reçoit le code dans son secteur 0 et la clé Aime, comme une
//      vraie carte Aime ; puis le code est enregistré sur le serveur (un nouveau compte)
// Un badge qu'on ne peut pas écrire (NTAG, FeliCa, clés inconnues) : son identifiant donne déjà un code,
// celui que les lecteurs des émulateurs lisent ; « Enregistrer l'identifiant » le crée sur le serveur.
// « Réinitialiser le badge » : un badge écrit par Badge NFC (ou une Aime) redevient vierge (secteur 0 à la clé
// d'usine) ; le compte reste sur le serveur.

using System.Text;

ApplicationConfiguration.Initialize();
Application.Run(new MainForm());

sealed class Settings
{
    public string Host = "192.168.10.3";
    public int Port = 22345;
    public int Web = 8088;
    public string Key = "Copyright(C)SEGA";
    public string Prefix = "5";
    public string Reader = "";
    public bool Register = true;
    public string Registre = "";  // badges.csv: empty = next to the program; a folder or a .csv (e.g. a share)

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
                "\r\n; REGISTRE : dossier (ou fichier .csv) du registre des badges ; vide = à côté du programme\r\nREGISTRE=" + Registre + "\r\n", Encoding.UTF8);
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
    readonly ComboBox reader = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 330 };
    readonly Label badge = new() { AutoSize = true, Text = "Aucun badge lu." };
    readonly TextBox code = new() { Width = 230, MaxLength = 29, Font = new Font(FontFamily.GenericMonospace, 11) };
    readonly CheckBox register = new() { AutoSize = true, Text = "Enregistrer aussi le code sur le serveur (crée le compte)" };
    readonly Button read = new() { Text = "Lire le badge", AutoSize = true };
    readonly Button find = new() { Text = "Trouver un code libre", AutoSize = true };
    readonly Button burn = new() { Text = "Écrire le badge", AutoSize = true, Enabled = false };
    readonly Button check = new() { Text = "Vérifier ce code", AutoSize = true };
    readonly Button useId = new() { Text = "Enregistrer l'identifiant", AutoSize = true, Enabled = false };
    readonly Button wipe = new() { Text = "Réinitialiser le badge", AutoSize = true, Enabled = false };
    readonly TextBox owner = new() { Width = 230, MaxLength = 80 };
    readonly Button records = new() { Text = "Badges enregistrés…", AutoSize = true };
    readonly TextBox log = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, Font = new Font(FontFamily.GenericMonospace, 9) };

    string kind = "";       // vierge, aime, autre
    string existing = "";   // the code already on the badge
    string uidCode = "";    // the code its identifier gives
    string readUid = "";    // the badge last read

    public MainForm()
    {
        Text = "Badge NFC – préparer un badge pour les bornes";
        Width = 740;
        Height = 620;
        StartPosition = FormStartPosition.CenterScreen;
        host.Text = cfg.Host;
        port.Value = Math.Clamp(cfg.Port, 1, 65535);
        key.Text = cfg.Key;
        prefix.Text = cfg.Prefix;
        register.Checked = cfg.Register;

        var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(8) };
        top.Controls.Add(Row(new Label { Text = "Serveur", AutoSize = true, Anchor = AnchorStyles.Left }, host,
            new Label { Text = "Port", AutoSize = true }, port, new Label { Text = "Clé Aimedb", AutoSize = true }, key));
        var refresh = new Button { Text = "↻", Width = 30 };
        top.Controls.Add(Row(new Label { Text = "Lecteur", AutoSize = true }, reader, refresh, read));
        top.Controls.Add(Row(badge));
        top.Controls.Add(Row(new Label { Text = "Préfixe", AutoSize = true }, prefix, find, new Label { Text = "Code", AutoSize = true }, code, check));
        top.Controls.Add(Row(new Label { AutoSize = true, ForeColor = SystemColors.GrayText,
            Text = "Code (20 chiffres) : généré par « Trouver un code libre » ou saisi à la main (espaces et tirets retirés)." }));
        top.Controls.Add(Row(new Label { Text = "Nom du joueur", AutoSize = true }, owner,
            new Label { AutoSize = true, ForeColor = SystemColors.GrayText, Text = "(facultatif, noté dans le registre des badges)" }));
        top.Controls.Add(Row(register));
        top.Controls.Add(Row(burn, useId, wipe, records));
        Controls.Add(log);
        Controls.Add(top);

        refresh.Click += (_, _) => FillReaders();
        read.Click += (_, _) => Run(ReadBadge);
        find.Click += (_, _) => Run(FindCode);
        check.Click += (_, _) => Run(CheckCode);
        burn.Click += (_, _) => Run(Burn);
        useId.Click += (_, _) => Run(UseId);
        wipe.Click += (_, _) => Run(Wipe);
        code.TextChanged += (_, _) => burn.Enabled = Valid(Digits(code.Text));
        FormClosing += (_, _) => { Collect(); cfg.Save(); };
        records.Click += (_, _) => ShowRecords();
        FillReaders();
        Registre.Backup(cfg.Registre, Write);
        try
        {
            var n = Registre.ImportLog(cfg.Registre);
            if (n > 0)
                Write("Registre des badges : " + n + " badge(s) repris du journal BadgeNfc.log.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Write("Registre : reprise du journal impossible (" + e.Message + ").");
        }
        Write("Pose un badge sur le lecteur puis « Lire le badge ».");
    }

    void ShowRecords()
    {
        using var f = new BadgesForm(cfg.Registre);
        if (f.ShowDialog(this) == DialogResult.OK && f.Chosen is { } e)
        {
            code.Text = e.Code;
            if (owner.Text.Trim().Length == 0)
                owner.Text = e.Proprietaire;
            Write("Code " + e.Code + " repris du registre" + (e.Proprietaire.Length > 0 ? " (" + e.Proprietaire + ")" : "") +
                  " : pose un badge vierge (ou le sien) puis « Écrire le badge ». Le compte existe déjà, aucun nouveau n'est créé.");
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
            Write("Aucun lecteur PC/SC trouvé (branche-le, puis ↻).");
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
        read.Enabled = find.Enabled = check.Enabled = true;
        burn.Enabled = Valid(Digits(code.Text));
        useId.Enabled = kind == "autre" && uidCode.Length == 20;
        useId.Text = useId.Enabled ? "Enregistrer l'identifiant (" + uidCode + ")" : "Enregistrer l'identifiant";
        wipe.Enabled = kind.Length > 0;
        if (error != null)
        {
            Write("✗ " + error);
            MessageBox.Show(this, error, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    Aimedb Server() => new(cfg.Host, cfg.Port, cfg.Key);

    static readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(3) };

    // "compte n°X — pseudos : A (Initial D Zero), …": the names come from the server's /badge/ page (frontend
    // port); an older server without it gives only the number
    string Who(int userId, string c)
    {
        var who = "compte n°" + userId;
        var names = Pseudos(c);
        return names == null ? who : who + (names.Length > 0 ? " — pseudos : " + names : " — aucun pseudo de jeu enregistré");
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
                names.Add(un + " (compte)");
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

    // A line in the badge record (badges.csv), with the account and names when the server gives them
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
        kind = existing = uidCode = readUid = "";
        if (cfg.Reader.Length == 0)
            return "Aucun lecteur choisi.";
        using var c = Badge.Open(cfg.Reader, out var why);
        if (c == null)
        {
            Invoke(() => badge.Text = "Aucun badge lu.");
            return why;
        }
        uidCode = Badge.FromId(c.UidBytes);
        readUid = c.Uid;
        var k = Badge.Kind(c, out existing);
        kind = k ?? "autre";
        var text = kind switch
        {
            "vierge" => "MIFARE Classic vierge (clé d'usine) : on peut y écrire un code.",
            "aime" => "Déjà une carte Aime" + (existing.Length > 0 ? " : code " + existing : "") + ". On peut le réécrire.",
            _ => "Badge non inscriptible (NTAG, FeliCa ou clés inconnues) : son identifiant donne le code " + uidCode + ".",
        };
        p.Report("Badge " + c.Uid + " — " + text);
        Badge.Beep(c);
        var shown = existing.Length > 0 ? existing : kind == "autre" ? uidCode : "";
        if (shown.Length == 20)
        {
            try
            {
                var a = Server().Lookup(shown);
                p.Report(a.UserId > 0 ? "Sur le serveur : code " + shown + " = " + Who(a.UserId, shown) + "." : "Sur le serveur : code " + shown + " encore inconnu.");
            }
            catch (Exception e) when (e is IOException or System.Net.Sockets.SocketException or AggregateException)
            {
                p.Report("Serveur injoignable : " + e.Message);
            }
        }
        Invoke(() =>
        {
            badge.Text = "Badge " + c.Uid + " : " + kind;
            if (kind == "aime" && existing.Length == 20 && !Valid(Digits(code.Text)))
                code.Text = existing;
        });
        return null;
    }

    string? FindCode(IProgress<string> p)
    {
        var pre = cfg.Prefix;
        if (pre.Length > 8)
            return "Préfixe trop long.";
        if (pre.StartsWith('3') || pre.StartsWith("010"))
            p.Report("Attention : les codes en 3… ou 010… sont pris pour des Banapass / cartes à puce par le serveur.");
        var db = Server();
        for (var i = 0; i < 25; i++)
        {
            var c = Badge.NewCode(pre);
            var a = db.Lookup(c);
            if (a.UserId <= 0)
            {
                p.Report("Code libre : " + c + " (aucune carte ne l'a sur " + cfg.Host + ").");
                Invoke(() => code.Text = c);
                return null;
            }
            p.Report(c + " déjà pris, un autre…");
        }
        return "Pas de code libre trouvé en 25 essais : change le préfixe.";
    }

    static void Warn(string c, IProgress<string> p)
    {
        if (c.StartsWith('3') || c.StartsWith("010"))
            p.Report("Attention : un code en 3… ou 010… est pris pour une Banapass / carte à puce par le serveur.");
    }

    string? CheckCode(IProgress<string> p)
    {
        var c = Digits((string)Invoke(() => code.Text));
        if (!Valid(c))
            return "Le code doit faire 20 chiffres (il en a " + c.Length + ").";
        Warn(c, p);
        var a = Server().Lookup(c);
        p.Report(a.UserId > 0 ? "Code " + c + " : déjà pris sur le serveur, " + Who(a.UserId, c) + "." : "Code " + c + " : libre sur le serveur.");
        return null;
    }

    string? Burn(IProgress<string> p)
    {
        var c0 = Digits((string)Invoke(() => code.Text));
        if (!Valid(c0))
            return "Le code doit faire 20 chiffres (il en a " + c0.Length + ").";
        Warn(c0, p);
        // the badge is read again here, whatever an earlier « Lire le badge » found (or if it was never pressed):
        // the write never depends on a stale state
        p.Report("Écriture : lecture du badge…");
        using (var c = Badge.Open(cfg.Reader, out var why0))
        {
            if (c == null)
                return "Écriture impossible : " + why0 + ".";
            var k = Badge.Kind(c, out var onCard);
            readUid = c.Uid;
            uidCode = Badge.FromId(c.UidBytes);
            if (k == null)
            {
                kind = "autre";
                existing = "";
                Invoke(() => badge.Text = "Badge " + c.Uid + " : autre");
                return "Ce badge ne peut pas être écrit (NTAG, FeliCa, Banapass ou clés inconnues) : rien n'a été écrit ni enregistré.\r\n" +
                       "Son identifiant donne déjà le code " + uidCode + " : « Enregistrer l'identifiant » crée son compte.";
            }
            kind = k;
            existing = onCard;
            p.Report("Badge " + c.Uid + " : " + (k == "vierge" ? "vierge (clé d'usine)" : "carte Aime" + (onCard.Length > 0 ? ", code " + onCard : "")) + ".");
            Invoke(() => badge.Text = "Badge " + c.Uid + " : " + k);
        }
        if (kind == "aime" && existing.Length == 20 && existing != c0)
        {
            var ok = (DialogResult)Invoke(() => MessageBox.Show(this,
                "Ce badge porte déjà le code " + existing + ".\r\nLe remplacer par " + c0 + " ?\r\n(le compte de l'ancien code reste sur le serveur)",
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question));
            if (ok != DialogResult.Yes)
                return null;
        }
        var db = Server();
        var a = db.Lookup(c0);
        if (a.UserId > 0 && c0 != existing)
        {
            var who = Who(a.UserId, c0);
            p.Report("Code " + c0 + " : déjà pris, " + who + ".");
            var same = (DialogResult)Invoke(() => MessageBox.Show(this,
                "Le code " + c0 + " appartient déjà à un compte :\r\n" + who + "\r\n\r\n" +
                "Vérifie que c'est bien le tien.\r\nÉcrire quand même ce badge pour ce compte ?\r\n(le badge deviendra une copie de cette carte et jouera sur le même compte)",
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question));
            if (same != DialogResult.Yes)
                return null;
        }
        using (var c = Badge.Open(cfg.Reader, out var why))
        {
            if (c == null)
                return "Écriture impossible : " + why + " (badge retiré ?).";
            if (c.Uid != readUid)
                return "Ce n'est plus le même badge sur le lecteur (" + c.Uid + " au lieu de " + readUid + ") : rien n'a été écrit.";
            p.Report("Écriture du code " + c0 + " (" + (kind == "aime" ? "clé Aime" : "clé d'usine") + ")…");
            if (!Badge.Burn(c, c0, kind == "aime", out why))
                return "Écriture ratée : " + why + ". Rien n'a été enregistré sur le serveur.";
            Badge.Beep(c);
            p.Report("✓ Badge " + c.Uid + " écrit et relu : code " + c0 + ", clé Aime.");
            kind = "aime";
            existing = c0;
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
            return "Lis d'abord le badge.";
        if (kind == "autre")
            return "Rien à effacer sur ce badge : ce n'est pas un MIFARE Classic que Badge NFC sait ouvrir " +
                   "(Banapass, autre clé, NTAG ou FeliCa). Son code vient de son identifiant, gravé dans la puce.";
        var shown = existing.Length == 20 ? existing : "";
        var who = "";
        if (shown.Length > 0)
        {
            try
            {
                var a = Server().Lookup(shown);
                who = a.UserId > 0 ? "Sur le serveur : " + Who(a.UserId, shown) + "." : "Sur le serveur : ce code n'a pas de compte.";
            }
            catch (Exception e) when (e is IOException or System.Net.Sockets.SocketException or AggregateException)
            {
                who = "Serveur injoignable, compte inconnu (" + e.Message + ").";
            }
            p.Report("Code " + shown + " — " + who);
        }
        var question = (shown.Length > 0 ? "Effacer le code " + shown + " de ce badge ?\r\n\r\n" + who : "Remettre ce badge à l'état vierge ?") +
            "\r\n\r\nLe compte sur le serveur n'est pas supprimé, seul le badge redevient vierge (clé d'usine)." +
            "\r\nLe bloc 0 (constructeur) et les autres secteurs ne sont pas touchés.";
        var ok = (DialogResult)Invoke(() => MessageBox.Show(this, question, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2));
        if (ok != DialogResult.Yes)
        {
            p.Report("Réinitialisation annulée.");
            return null;
        }
        using var c = Badge.Open(cfg.Reader, out var why);
        if (c == null)
            return why;
        if (c.Uid != readUid)
            return "Ce n'est plus le même badge sur le lecteur (" + c.Uid + " au lieu de " + readUid + ") : relis-le.";
        p.Report("Réinitialisation du badge " + c.Uid + "…");
        if (!Badge.Wipe(c, p.Report, out var deja, out why))
            return "Réinitialisation ratée : " + why;
        Badge.Beep(c);
        p.Report(deja ? "Ce badge était déjà vierge : rien n'a été écrit." : "✓ Badge " + c.Uid + " vierge (clé d'usine)" + (shown.Length > 0 ? ", le code " + shown + " n'y est plus" : "") + ". Le compte du serveur est intact.");
        kind = "vierge";
        existing = "";
        Invoke(() => badge.Text = "Badge " + c.Uid + " : vierge");
        return null;
    }

    // Only for a badge that cannot be written: its identifier's code becomes its account. A writable badge gets
    // its account from « Écrire le badge » (the code written), never two.
    string? UseId(IProgress<string> p)
    {
        if (uidCode.Length != 20)
            return "Lis d'abord le badge.";
        if (kind != "autre")
            return "Ce badge peut être écrit : utilise « Écrire le badge », qui enregistre le code écrit (un seul compte).";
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
            p.Report("Le code " + c + " est déjà enregistré : " + Who(a.UserId, c) + ". Rien à faire.");
            return null;
        }
        a = db.Register(c);
        if (a.UserId <= 0)
            return "Le serveur refuse l'inscription (statut " + a.Status + ") : allow_user_registration désactivé ? La borne pourra quand même créer le compte au premier passage.";
        lastUser = a.UserId;
        p.Report("✓ Enregistré sur le serveur : code " + c + " = compte n°" + a.UserId + ".");
        return null;
    }
}
