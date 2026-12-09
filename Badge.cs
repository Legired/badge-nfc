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
    public static string? Kind(Card c, out string code)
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
