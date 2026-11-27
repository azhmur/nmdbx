using System.Runtime.InteropServices;

namespace libmdbx;

/// <summary>The results of <see cref="Env.Defrag"/>.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct MDBX_defrag_result
{
    /// <summary>The number of pages the database size was shrunk by, which can be negative.</summary>
    public nint pages_shrinked;
    public nuint pages_moved;
    public nuint pages_scheduled;
    public nuint pages_retained;
    public nuint pages_left;
    public nuint pages_whole;
    public nuint obstructed_pgno;
    public nuint obstructed_span;
    public ulong obstructed_txnid;

    // The types of obstructor_tid and obstructor_pid depend on the platform, which shifts the following fields.
    private uint word0, word1, word2, word3, word4, word5;

    public nuint spent_time_dot16;

    public readonly ulong obstructor_tid => OperatingSystem.IsWindows() ? this.word0 : this.word0 | (ulong)this.word1 << 32;

    public readonly uint obstructor_pid => OperatingSystem.IsWindows() ? this.word1 : this.word2;

    public readonly uint rough_estimation_cycle_progress_permille => OperatingSystem.IsWindows() ? this.word2 : this.word3;

    public readonly uint cycles => OperatingSystem.IsWindows() ? this.word3 : this.word4;

    public readonly uint stopping_reasons => OperatingSystem.IsWindows() ? this.word4 : this.word5;
}
