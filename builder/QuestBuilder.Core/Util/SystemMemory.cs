using System.Runtime.InteropServices;

namespace PeakQuest.Builder;

/// <summary>
/// The computer's memory. On Windows also the commit limit (RAM plus the page file): a process that would go over it
/// gets no more memory (Python: MemoryError), however much disk is free. Elsewhere only the total is known (macOS
/// swaps without a fixed limit).
/// </summary>
/// <param name="Total">Physical memory</param>
/// <param name="Available">Physical memory free for new allocations, null if unknown</param>
/// <param name="CommitLimit">RAM plus the page file's current size (Windows), null if unknown</param>
/// <param name="CommitAvailable">What can still be committed under that limit (Windows), null if unknown</param>
public sealed record MemoryStatus(long Total, long? Available, long? CommitLimit, long? CommitAvailable)
{
    public override string ToString() =>
        $"RAM {Gb(Total)} GB" + (Available is { } a ? $", {Gb(a)} GB free" : "") +
        (CommitLimit is { } l ? $"; commit limit {Gb(l)} GB" : "") +
        (CommitAvailable is { } c ? $", {Gb(c)} GB available" : "");

    public static string Gb(long bytes) => (bytes / (double)(1L << 30)).ToString("0.0",
        System.Globalization.CultureInfo.InvariantCulture);
}

public static class SystemMemory
{
    public static MemoryStatus Query()
    {
        if (OperatingSystem.IsWindows())
        {
            var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
            if (GlobalMemoryStatusEx(ref status))
                return new MemoryStatus((long)status.TotalPhys, (long)status.AvailPhys, (long)status.TotalPageFile,
                    (long)status.AvailPageFile);
        }
        return new MemoryStatus(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes, null, null, null);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;  // the commit limit, not the page file
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);
}
