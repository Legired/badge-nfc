using System.Security.Cryptography;
using System.Text;

// A MIFARE Classic 1K badge on a PC/SC reader (ACR122U and the like) made into an Aime card: sector 0's
// block 2 holds the 20-digit access code in BCD (bytes 6 to 15), the way the readers of windowsloader,
// linuxloader, flycast and the games read it; the sector's keys A and B become the Aime key, so a reader
// that knows only that key reads it too. The other sectors are left as they are.
static class Badge
{
    public static readonly byte[] DefaultKey = { 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF };
    public static readonly byte[] AimeKey = { 0x57, 0x43, 0x43, 0x46, 0x76, 0x32 };
    static readonly byte[] AccessBits = { 0xFF, 0x07, 0x80, 0x69 }; // transport configuration: keys A and B read and write

    const uint ShareShared = 2;
    const uint ProtoAny = 3;
    const uint LeaveCard = 0;
    const uint ResetCard = 1;

    public sealed class Card : IDisposable
    {
        public IntPtr Ctx, Handle;
        public uint Proto;
        public string Uid = "";
        public byte[] UidBytes = Array.Empty<byte>();

        public void Dispose()
        {
            if (Handle != IntPtr.Zero)
                WinSCard.Disconnect(Handle, LeaveCard);
            if (Ctx != IntPtr.Zero)
                WinSCard.Release(Ctx);
        }

        public void Reset() => WinSCard.Reconnect(Handle, ShareShared, ProtoAny, ResetCard, out Proto);
    }

    public static List<string> Readers()
    {
        var list = new List<string>();
        if (WinSCard.Establish(out var ctx) != 0)
            return list;
        var buf = new byte[4096];
        var n = buf.Length;
        if (WinSCard.ListReaders(ctx, buf, ref n) == 0)
            list.AddRange(Encoding.ASCII.GetString(buf, 0, Math.Max(0, n)).Split('\0', StringSplitOptions.RemoveEmptyEntries));
        WinSCard.Release(ctx);
        return list;
    }

    // The badge on that reader, or null (with why)
    public static Card? Open(string reader, out string why)
    {
        why = "";
        var c = new Card();
        if (WinSCard.Establish(out c.Ctx) != 0)
        {
            why = "service Carte à puce (PC/SC) indisponible";
            return null;
        }
        if (WinSCard.Connect(c.Ctx, reader, ShareShared, ProtoAny, out c.Handle, out c.Proto) != 0)
        {
            why = "aucun badge sur le lecteur";
            c.Dispose();
            return null;
        }
        var uid = new byte[16];
        var n = uid.Length;
        if (!Apdu(c, new byte[] { 0xFF, 0xCA, 0x00, 0x00, 0x00 }, uid, ref n) || n < 4 || n > 10)
        {
            why = "identifiant du badge illisible";
            c.Dispose();
            return null;
        }
        c.UidBytes = uid.AsSpan(0, n).ToArray();
        c.Uid = Convert.ToHexString(c.UidBytes);
        return c;
    }

    // Sector 0 opened with that key (A 0x60, B 0x61)
    public static bool Auth(Card c, byte[] key, byte type)
    {
        var load = new byte[11];
        load[0] = 0xFF;
        load[1] = 0x82;
        load[4] = 0x06;
        key.CopyTo(load, 5);
        var auth = new byte[] { 0xFF, 0x86, 0x00, 0x00, 0x05, 0x01, 0x00, 0x00, type, 0x00 };
        var ignore = new byte[8];
        var n = 0;
        return Apdu(c, load, ignore, ref n) && Apdu(c, auth, ignore, ref n);
    }

    public static byte[]? Read(Card c, int block)
    {
        var data = new byte[16];
        var n = 16;
        return Apdu(c, new byte[] { 0xFF, 0xB0, 0x00, (byte)block, 0x10 }, data, ref n) && n == 16 ? data : null;
    }

    static bool Write(Card c, int block, byte[] data)
    {
        if (block == 0 || block > 3)
            throw new ArgumentOutOfRangeException(nameof(block), "seuls les blocs 1 à 3 du secteur 0 s'écrivent");
        var cmd = new byte[5 + 16];
        cmd[0] = 0xFF;
        cmd[1] = 0xD6;
        cmd[3] = (byte)block;
        cmd[4] = 0x10;
        data.CopyTo(cmd, 5);
        var ignore = new byte[8];
        var n = 0;
        return Apdu(c, cmd, ignore, ref n);
    }

    // What the badge is now: "vierge" (default key), "aime" (Aime key, its code in code), or null (unknown keys)
    // Tried twice: a badge just laid on the reader sometimes refuses its first authentication
    public static string? Kind(Card c, out string code)
    {
        var k = KindOnce(c, out code);
        if (k != null)
            return k;
        c.Reset();
        return KindOnce(c, out code);
    }

    static string? KindOnce(Card c, out string code)
    {
        code = "";
        if (Auth(c, DefaultKey, 0x60))
        {
            var b2 = Read(c, 2);
            if (b2 != null && FromBcd(b2.AsSpan(6, 10), out var existing))
                code = existing;
            return "vierge";
        }
        c.Reset();
        foreach (var type in new byte[] { 0x61, 0x60 })
        {
            if (Auth(c, AimeKey, type))
            {
                var b2 = Read(c, 2);
                if (b2 != null && FromBcd(b2.AsSpan(6, 10), out var existing))
                    code = existing;
                return "aime";
            }
            c.Reset();
        }
        return null;
    }

    // Writes the access code and the Aime keys; then reads it back with the Aime key
    public static bool Burn(Card c, string accessCode, bool aime, out string why)
    {
        why = "";
        c.Reset();
        var opened = aime ? Auth(c, AimeKey, 0x61) || (Reset(c) && Auth(c, AimeKey, 0x60)) : Auth(c, DefaultKey, 0x60);
        if (!opened)
        {
            why = "le secteur 0 refuse la clé";
            return false;
        }
        var block2 = new byte[16];
        ToBcd(accessCode).CopyTo(block2, 6);
        if (!Write(c, 1, new byte[16]) || !Write(c, 2, block2))
        {
            why = "écriture des blocs 1 et 2 refusée";
            return false;
        }
        var trailer = new byte[16];
        AimeKey.CopyTo(trailer, 0);
        AccessBits.CopyTo(trailer, 6);
        AimeKey.CopyTo(trailer, 10);
        if (!Write(c, 3, trailer))
        {
            why = "écriture des clés (bloc 3) refusée : le code est écrit, les clés sont restées celles d'avant";
            return false;
        }
        c.Reset();
        if (!Auth(c, AimeKey, 0x60))
        {
            why = "relecture : la clé Aime est refusée";
            return false;
        }
        var check = Read(c, 2);
        if (check == null || !FromBcd(check.AsSpan(6, 10), out var back) || back != accessCode)
        {
            why = "relecture : le code lu n'est pas celui écrit";
            return false;
        }
        return true;
    }

    // Sector 0's access conditions (C1 C2 C3 as a number 0-7) of block n, from the trailer's bytes 6 to 8;
    // null when the inverted copies do not match (a trailer written wrong, or not read)
    public static int[]? AccessOf(ReadOnlySpan<byte> trailer)
    {
        int b6 = trailer[6], b7 = trailer[7], b8 = trailer[8];
        if ((b6 & 0x0F) != (~(b7 >> 4) & 0x0F) || (b6 >> 4) != (~b8 & 0x0F) || (b7 & 0x0F) != (~(b8 >> 4) & 0x0F))
            return null;
        var acc = new int[4];
        for (var n = 0; n < 4; n++)
            acc[n] = ((b7 >> (4 + n)) & 1) << 2 | ((b8 >> n) & 1) << 1 | ((b8 >> (4 + n)) & 1);
        return acc;
    }

    // May that key (A 0x60, B 0x61) rewrite blocks 1 and 2 and the whole trailer (keys and access bits)?
    // Trailer 001 (transport): key A writes it all; 011: key B. Data blocks 000: A or B write; 100, 110, 011: B only.
    static bool CanWipe(int[] acc, byte type)
    {
        bool DataOk(int a) => a == 0 || (type == 0x61 && a is 4 or 6 or 3);
        return (acc[3] == 1 && type == 0x60 || acc[3] == 3 && type == 0x61) && DataOk(acc[1]) && DataOk(acc[2]);
    }

    public static readonly byte[] FactoryTrailer =
        { 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x07, 0x80, 0x69, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF };

    // Sector 0 back to the factory state: blocks 1 and 2 zeroed, then (last) the trailer FF..FF | FF 07 80 69 | FF..FF.
    // Block 0 (the maker's) and the other sectors are never touched. Nothing is written unless the sector's access
    // bits allow the key that opened it to rewrite all three blocks. False with why; deja when it was already blank.
    public static bool Wipe(Card c, Action<string> log, out bool deja, out string why)
    {
        why = "";
        deja = false;
        // the factory trailer itself is checked first: a wrong access byte would lock the sector for good
        var f = AccessOf(FactoryTrailer);
        if (f == null || f[0] != 0 || f[1] != 0 || f[2] != 0 || f[3] != 1)
        {
            why = "valeur usine du bloc 3 incohérente (rien n'a été écrit)";
            return false;
        }

        var tries = new (byte[] Key, byte Type, string Name)[]
        {
            (AimeKey, 0x60, "clé Aime A"), (AimeKey, 0x61, "clé Aime B"), (DefaultKey, 0x60, "clé d'usine A"), (DefaultKey, 0x61, "clé d'usine B"),
        };
        (byte[] Key, byte Type, string Name)? use = null;
        var opened = false;
        foreach (var t in tries)
        {
            c.Reset();
            if (!Auth(c, t.Key, t.Type))
                continue;
            opened = true;
            var tr = Read(c, 3);
            var acc = tr == null ? null : AccessOf(tr);
            if (tr == null || acc == null)
            {
                log("Secteur 0 ouvert (" + t.Name + "), mais ses bits d'accès sont illisibles.");
                continue;
            }
            var bits = Convert.ToHexString(tr.AsSpan(6, 4));
            if (!CanWipe(acc, t.Type))
            {
                log("Secteur 0 ouvert (" + t.Name + "), bits d'accès " + bits + " : cette clé ne peut pas tout réécrire.");
                continue;
            }
            log("Secteur 0 ouvert avec la " + t.Name + ", bits d'accès " + bits + " : réécriture permise.");
            if (ReferenceEquals(t.Key, DefaultKey))
            {
                var b1 = Read(c, 1);
                var b2 = Read(c, 2);
                if (b1 != null && b2 != null && b1.All(x => x == 0) && b2.All(x => x == 0) && tr.AsSpan(6, 4).SequenceEqual(FactoryTrailer.AsSpan(6, 4)))
                {
                    deja = true;
                    return true;
                }
            }
            use = t;
            break;
        }
        if (use is not { } u)
        {
            why = opened
                ? "les bits d'accès du secteur 0 ne permettent pas de le remettre à zéro (rien n'a été écrit)"
                : "le secteur 0 refuse la clé Aime et la clé d'usine (rien n'a été écrit)";
            return false;
        }

        // 1. blocks 1 and 2 to zero, read back
        var zero = new byte[16];
        if (!Write(c, 1, zero) || !Write(c, 2, zero))
        {
            why = "écriture des blocs 1 et 2 refusée (les clés n'ont pas été touchées)";
            return false;
        }
        var r1 = Read(c, 1);
        var r2 = Read(c, 2);
        if (r1 == null || r2 == null || r1.Any(x => x != 0) || r2.Any(x => x != 0))
        {
            why = "relecture des blocs 1 et 2 : pas à zéro (les clés n'ont pas été touchées)";
            return false;
        }
        log("Blocs 1 et 2 remis à zéro et relus.");

        // 2. the trailer, last
        if (!Write(c, 3, FactoryTrailer))
        {
            why = "écriture du bloc 3 refusée : le code est effacé mais les clés sont restées celles d'avant (" + u.Name + ")";
            return false;
        }
        log("Bloc 3 écrit : clés d'usine FFFFFFFFFFFF, bits d'accès FF078069.");

        // 3. read back with the factory key
        c.Reset();
        if (!Auth(c, DefaultKey, 0x60))
        {
            why = "relecture : la clé d'usine est refusée";
            return false;
        }
        var v1 = Read(c, 1);
        var v2 = Read(c, 2);
        var v3 = Read(c, 3);
        if (v1 == null || v2 == null || v3 == null || v1.Any(x => x != 0) || v2.Any(x => x != 0) || !v3.AsSpan(6, 4).SequenceEqual(FactoryTrailer.AsSpan(6, 4)))
        {
            why = "relecture avec la clé d'usine : le secteur 0 n'est pas vierge";
            return false;
        }
        log("Relu avec la clé d'usine : blocs 1-2 à zéro, bits d'accès FF078069.");
        return true;
    }

    static bool Reset(Card c)
    {
        c.Reset();
        return true;
    }

    public static void Beep(Card c)
    {
        // ACR122U: buzzer 100 ms, LED green (ignored by other readers)
        var ignore = new byte[8];
        var n = 0;
        Apdu(c, new byte[] { 0xFF, 0x00, 0x40, 0x2E, 0x04, 0x01, 0x00, 0x01, 0x01 }, ignore, ref n);
    }

    // The code the readers give a badge they cannot open (NTAG, FeliCa, other keys): its identifier as a number
    public static string FromId(ReadOnlySpan<byte> id)
    {
        System.Numerics.BigInteger v = 0;
        for (var i = 0; i < Math.Min(id.Length, 8); i++)
            v = (v << 8) | id[i];
        return v.ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(20, '0');
    }

    // A random 20-digit code starting with prefix
    public static string NewCode(string prefix)
    {
        var sb = new StringBuilder(prefix);
        while (sb.Length < 20)
            sb.Append((char)('0' + RandomNumberGenerator.GetInt32(10)));
        return sb.ToString();
    }

    public static byte[] ToBcd(string digits)
    {
        var b = new byte[10];
        for (var i = 0; i < 10; i++)
            b[i] = (byte)((digits[i * 2] - '0') << 4 | (digits[i * 2 + 1] - '0'));
        return b;
    }

    public static bool FromBcd(ReadOnlySpan<byte> b, out string digits)
    {
        var sb = new StringBuilder(20);
        var nonzero = false;
        foreach (var x in b)
        {
            if ((x >> 4) > 9 || (x & 15) > 9)
            {
                digits = "";
                return false;
            }
            nonzero |= x != 0;
            sb.Append((char)('0' + (x >> 4))).Append((char)('0' + (x & 15)));
        }
        digits = sb.ToString();
        return nonzero;
    }

    static bool Apdu(Card c, byte[] cmd, byte[] data, ref int n)
    {
        var buf = new byte[264];
        if (!WinSCard.Transmit(c.Handle, c.Proto, cmd, buf, out var got) || got < 2 || buf[got - 2] != 0x90 || buf[got - 1] != 0x00)
            return false;
        var k = Math.Min(got - 2, data.Length);
        if (n > 0)
            k = Math.Min(k, n);
        Buffer.BlockCopy(buf, 0, data, 0, k);
        n = got - 2;
        return true;
    }
}
