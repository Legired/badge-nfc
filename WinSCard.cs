using System.Runtime.InteropServices;

static class WinSCard
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    public struct ReaderState
    {
        public string szReader;
        public IntPtr pvUserData;
        public uint dwCurrentState;
        public uint dwEventState;
        public uint cbAtr;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 36)]
        public byte[] rgbAtr;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Pci
    {
        public uint Protocol;
        public int Length;
    }

    [DllImport("winscard.dll")]
    static extern int SCardEstablishContext(uint scope, IntPtr r1, IntPtr r2, out IntPtr ctx);

    [DllImport("winscard.dll")]
    static extern int SCardReleaseContext(IntPtr ctx);

    [DllImport("winscard.dll", EntryPoint = "SCardListReadersA")]
    static extern int SCardListReaders(IntPtr ctx, string? groups, byte[]? readers, ref int size);

    [DllImport("winscard.dll", EntryPoint = "SCardConnectA", CharSet = CharSet.Ansi)]
    static extern int SCardConnect(IntPtr ctx, string reader, uint share, uint proto, out IntPtr card, out uint active);

    [DllImport("winscard.dll")]
    static extern int SCardDisconnect(IntPtr card, uint disposition);

    [DllImport("winscard.dll")]
    static extern int SCardReconnect(IntPtr card, uint share, uint proto, uint init, out uint active);

    [DllImport("winscard.dll", EntryPoint = "SCardGetStatusChangeA", CharSet = CharSet.Ansi)]
    static extern int SCardGetStatusChange(IntPtr ctx, uint timeout, [In, Out] ReaderState[] states, uint count);

    [DllImport("winscard.dll", EntryPoint = "SCardStatusA")]
    static extern int SCardStatus(IntPtr card, byte[] name, ref int nameLen, out uint state, out uint proto, byte[] atr, ref int atrLen);

    [DllImport("winscard.dll")]
    static extern int SCardTransmit(IntPtr card, ref Pci send, byte[] cmd, int cmdLen, IntPtr recvPci, byte[] buf, ref int bufLen);

    [DllImport("winscard.dll")]
    static extern int SCardControl(IntPtr card, uint code, byte[] send, int sendLen, byte[] recv, int recvLen, out int got);

    public static int Establish(out IntPtr ctx) => SCardEstablishContext(0, IntPtr.Zero, IntPtr.Zero, out ctx);
    public static int Release(IntPtr ctx) => SCardReleaseContext(ctx);
    public static int ListReaders(IntPtr ctx, byte[] buf, ref int n) => SCardListReaders(ctx, null, buf, ref n);
    public static int Connect(IntPtr ctx, string reader, uint share, uint proto, out IntPtr card, out uint active) =>
        SCardConnect(ctx, reader, share, proto, out card, out active);
    public static int Disconnect(IntPtr card, uint how) => SCardDisconnect(card, how);
    public static int Reconnect(IntPtr card, uint share, uint proto, uint init, out uint active) =>
        SCardReconnect(card, share, proto, init, out active);
    public static int StatusChange(IntPtr ctx, uint timeout, ReaderState[] states) =>
        SCardGetStatusChange(ctx, timeout, states, (uint)states.Length);
    public static int Status(IntPtr card, byte[] name, ref int nameLen, out uint state, out uint proto, byte[] atr, ref int atrLen) =>
        SCardStatus(card, name, ref nameLen, out state, out proto, atr, ref atrLen);

    public static bool Transmit(IntPtr card, uint proto, byte[] cmd, byte[] buf, out int got)
    {
        var pci = new Pci { Protocol = proto == 1 ? 1u : 2u, Length = Marshal.SizeOf<Pci>() };
        got = buf.Length;
        return SCardTransmit(card, ref pci, cmd, cmd.Length, IntPtr.Zero, buf, ref got) == 0;
    }

    public static int Control(IntPtr card, uint code, byte[] send, int sendLen, byte[] recv, out int got) =>
        SCardControl(card, code, send, sendLen, recv, recv.Length, out got);
}
