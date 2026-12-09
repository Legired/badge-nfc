using System.Text;
using System.Text.RegularExpressions;

// The local record of the badges made (badges.csv): one line per badge written or identifier registered, added
// at the end (the file is never rewritten), so a lost badge can be made again from its code without the server.
// CSV UTF-8, « ; » between fields (Excel in French opens it as is), quotes around a field that needs them.
// Where: next to the program, or the folder (or file) REGISTRE= of BadgeNfc.ini, e.g. a share every cabinet
// writes to; when that one cannot be reached the line goes to the local file, and the log says so.
static partial class Registre
{
    public sealed record Entry(string Date, string Code, string Uid, string Type, string Compte, string Pseudos, string Poste, string Proprietaire);

    const string Header = "date;code;uid;type;compte;pseudos;poste;proprietaire";

    public static string Local => Path.Combine(AppContext.BaseDirectory, "badges.csv");

    // The file the setting names (a folder: badges.csv in it), or the local one
    public static string FileOf(string setting)
    {
        setting = setting.Trim().Trim('"');
        if (setting.Length == 0)
            return Local;
        return setting.EndsWith(".csv", StringComparison.OrdinalIgnoreCase) ? setting : Path.Combine(setting, "badges.csv");
    }

    // At start: badges.csv.bak, a copy of the record as it was (local and shared one)
    public static void Backup(string setting, Action<string> log)
    {
        foreach (var f in new[] { Local, FileOf(setting) }.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                if (File.Exists(f))
                    File.Copy(f, f + ".bak", true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                log("Registre : copie de sauvegarde de " + f + " impossible (" + e.Message + ").");
            }
        }
    }

    // Adds the line; the message for the log says where (the local file when the shared one cannot be written)
    public static string Add(string setting, Entry e)
    {
        var line = string.Join(";", new[] { e.Date, e.Code, e.Uid, e.Type, e.Compte, e.Pseudos, e.Poste, e.Proprietaire }.Select(Field));
        var main = FileOf(setting);
        string? failed = null;
        for (var i = 0; i < 3; i++)
        {
            try
            {
                Append(main, line);
                return "Registre : badge noté dans " + main + ".";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                failed = ex.Message;
                Thread.Sleep(300);  // another cabinet writing the shared file
            }
        }
        if (!string.Equals(main, Local, StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                Append(Local, line);
                return "Registre partagé " + main + " injoignable (" + failed + ") : badge noté dans le registre local " + Local + ".";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                failed = ex.Message;
            }
        }
        return "✗ Registre : badge NON noté (" + failed + "). Note le code à la main : " + e.Code;
    }

    static void Append(string file, string line)
    {
        var dir = Path.GetDirectoryName(file);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        using var fs = new FileStream(file, FileMode.Append, FileAccess.Write, FileShare.Read);
        using var w = new StreamWriter(fs, new UTF8Encoding(fs.Length == 0));  // BOM on a new file: Excel reads the accents
        if (fs.Length == 0)
            w.Write(Header + "\r\n");
        w.Write(line + "\r\n");
    }

    static string Field(string s)
    {
        s = (s ?? "").Replace("\r", " ").Replace("\n", " ");
        return s.IndexOfAny(new[] { ';', '"' }) >= 0 || s != s.Trim() ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
    }

    // Every line of the shared and the local record (the same line in both counted once)
    public static List<Entry> All(string setting, out string where)
    {
        var list = new List<Entry>();
        var seen = new HashSet<string>();
        var files = new[] { FileOf(setting), Local }.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var notes = new List<string>();
        foreach (var f in files)
        {
            try
            {
                if (!File.Exists(f))
                    continue;
                string[] lines;
                using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var r = new StreamReader(fs, Encoding.UTF8))
                    lines = r.ReadToEnd().Split('\n');
                var n = 0;
                foreach (var raw in lines)
                {
                    var l = raw.TrimEnd('\r');
                    if (l.Length == 0 || l.StartsWith("date;", StringComparison.Ordinal))
                        continue;
                    var p = Split(l);
                    while (p.Count < 8)
                        p.Add("");
                    if (!seen.Add(l))
                        continue;
                    list.Add(new Entry(p[0], p[1], p[2], p[3], p[4], p[5], p[6], p[7]));
                    n++;
                }
                notes.Add(f + " (" + n + ")");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                notes.Add(f + " illisible : " + e.Message);
            }
        }
        where = notes.Count > 0 ? string.Join(", ", notes) : "aucun registre encore (" + files[0] + ")";
        return list;
    }

    static List<string> Split(string l)
    {
        var res = new List<string>();
        var sb = new StringBuilder();
        var q = false;
        for (var i = 0; i < l.Length; i++)
        {
            var ch = l[i];
            if (q)
            {
                if (ch == '"' && i + 1 < l.Length && l[i + 1] == '"') { sb.Append('"'); i++; }
                else if (ch == '"') q = false;
                else sb.Append(ch);
            }
            else if (ch == '"') q = true;
            else if (ch == ';') { res.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(ch);
        }
        res.Add(sb.ToString());
        return res;
    }

    // First start with this version: the badges BadgeNfc.log already tells of (written or registered)
    public static int ImportLog(string setting)
    {
        var log = Path.Combine(AppContext.BaseDirectory, "BadgeNfc.log");
        var mark = Path.Combine(AppContext.BaseDirectory, "badges-import-fait.txt");
        if (File.Exists(mark) || !File.Exists(log))
            return 0;
        var found = new List<Entry>();
        var known = All(setting, out _).Select(x => x.Code).ToHashSet();
        string[] lines;
        using (var fs = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        using (var r = new StreamReader(fs, Encoding.UTF8))
            lines = r.ReadToEnd().Split('\n');
        foreach (var raw in lines)
        {
            var l = raw.TrimEnd('\r');
            var w = Written().Match(l);
            if (w.Success && known.Add(w.Groups[3].Value))
            {
                found.Add(new Entry(w.Groups[1].Value, w.Groups[3].Value, w.Groups[2].Value, "écrit (repris du journal)", "", "", Environment.MachineName, ""));
                continue;
            }
            var g = Registered().Match(l);
            if (g.Success)
            {
                var i = found.FindIndex(x => x.Code == g.Groups[2].Value);
                if (i >= 0)
                    found[i] = found[i] with { Compte = g.Groups[3].Value };
                else if (known.Add(g.Groups[2].Value))
                    found.Add(new Entry(g.Groups[1].Value, g.Groups[2].Value, "", "enregistré (repris du journal)", g.Groups[3].Value, "", Environment.MachineName, ""));
            }
        }
        foreach (var e in found)
            Add(setting, e);
        try { File.WriteAllText(mark, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " : " + found.Count + " badge(s) repris de BadgeNfc.log\r\n"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return found.Count;
    }

    // "2026-12-09 12:40:00 ✓ Badge 04A1B2C3 écrit et relu : code 5…, clé Aime."
    [GeneratedRegex(@"^(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d) ✓ Badge ([0-9A-F]+) écrit et relu : code (\d{20})")]
    private static partial Regex Written();

    // "2026-12-09 12:40:01 ✓ Enregistré sur le serveur : code 5… = compte n°12."
    [GeneratedRegex(@"^(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d) ✓ Enregistré sur le serveur : code (\d{20}) = compte n°(\d+)")]
    private static partial Regex Registered();
}
