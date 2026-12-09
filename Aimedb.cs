using System.Buffers.Binary;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

// The Aime database (ArcServer's Aimedb, TCP 22345): AES-128-ECB frames, a 32-byte header then the body.
// lookup (04 -> 06): the access code's user, -1 when no card has it; register (05 -> 06): a new user and its card.
sealed class Aimedb
{
    public sealed record Answer(int Status, int UserId);

    readonly string host;
    readonly int port;
    readonly byte[] key;

    public Aimedb(string host, int port, string key)
    {
        this.host = host;
        this.port = port;
        this.key = Encoding.UTF8.GetBytes(key);
        if (this.key.Length is not (16 or 24 or 32))
            throw new ArgumentException("la clé Aimedb doit faire 16, 24 ou 32 caractères");
    }

    public Answer Lookup(string accessCode) => Request(0x04, accessCode);

    public Answer Register(string accessCode) => Request(0x05, accessCode);

    Answer Request(ushort cmd, string accessCode)
    {
        var req = new byte[0x30];
        var s = req.AsSpan();
        BinaryPrimitives.WriteUInt16LittleEndian(s, 0xA13E);       // magic
        BinaryPrimitives.WriteUInt16LittleEndian(s[2..], 0x3087);  // protocol
        BinaryPrimitives.WriteUInt16LittleEndian(s[4..], cmd);
        BinaryPrimitives.WriteUInt16LittleEndian(s[6..], (ushort)req.Length);
        Encoding.ASCII.GetBytes("SXXX").CopyTo(s[10..]);           // game
        BinaryPrimitives.WriteUInt32LittleEndian(s[16..], 1);       // store
        Encoding.ASCII.GetBytes("A69E01A8888").CopyTo(s[20..]);    // keychip
        Badge.ToBcd(accessCode).CopyTo(s[0x20..]);                  // access code, 10 bytes
        s[0x2A] = 0;                                                // company
        BinaryPrimitives.WriteUInt32LittleEndian(s[0x2C..], 0x04030201); // chip serial: none

        using var aes = Aes.Create();
        aes.Key = key;
        using var tcp = new TcpClient();
        if (!tcp.ConnectAsync(host, port).Wait(4000))
            throw new IOException("le serveur " + host + ":" + port + " ne répond pas");
        tcp.ReceiveTimeout = 5000;
        tcp.SendTimeout = 5000;
        var stream = tcp.GetStream();
        stream.Write(aes.EncryptEcb(req, PaddingMode.None));

        var first = new byte[16];
        stream.ReadExactly(first);
        var head = aes.DecryptEcb(first, PaddingMode.None);
        int length = BinaryPrimitives.ReadUInt16LittleEndian(head.AsSpan(6));
        if (length < 0x30 || length > 0x1000 || length % 16 != 0)
            throw new IOException("réponse Aimedb invalide (longueur " + length + ") : mauvaise clé ?");
        var all = new byte[length];
        first.CopyTo(all, 0);
        stream.ReadExactly(all, 16, length - 16);
        var plain = aes.DecryptEcb(all, PaddingMode.None);
        if (BinaryPrimitives.ReadUInt16LittleEndian(plain) != 0xA13E)
            throw new IOException("réponse Aimedb illisible : mauvaise clé ?");
        int status = BinaryPrimitives.ReadUInt16LittleEndian(plain.AsSpan(8));
        int user = BinaryPrimitives.ReadInt32LittleEndian(plain.AsSpan(0x20));
        try
        {
            // goodbye (66), so the server closes its side cleanly
            var bye = new byte[0x20];
            BinaryPrimitives.WriteUInt16LittleEndian(bye, 0xA13E);
            BinaryPrimitives.WriteUInt16LittleEndian(bye.AsSpan(2), 0x3087);
            BinaryPrimitives.WriteUInt16LittleEndian(bye.AsSpan(4), 0x66);
            BinaryPrimitives.WriteUInt16LittleEndian(bye.AsSpan(6), 0x20);
            stream.Write(aes.EncryptEcb(bye, PaddingMode.None));
        }
        catch (IOException) { }
        return new Answer(status, user);
    }
}
