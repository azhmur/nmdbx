using System.Runtime.InteropServices;
using System.Text;

namespace libmdbx;

/** \brief Latency of commit stages in 1/65536 of seconds units.
 * \warning This structure may be changed in future releases.
 * \see mdbx_txn_commit_ex() */
[StructLayout(LayoutKind.Sequential)]
public struct MDBX_commit_latency
{
    /** \brief Duration of preparation (commit child transactions, update
     * table's records and cursors destroying). */
    public uint preparation;
    /** \brief Duration of GC update by wall clock. */
    public uint gc_wallclock;
    /** \brief Duration of internal audit if enabled. */
    public uint audit;
    /** \brief Duration of writing dirty/modified data pages to a filesystem,
     * i.e. the summary duration of a `write()` syscalls during commit. */
    public uint write;
    /** \brief Duration of syncing written data to the disk/storage, i.e.
     * the duration of a `fdatasync()` or a `msync()` syscall during commit. */
    public uint sync;
    /** \brief Duration of transaction ending (releasing resources). */
    public uint ending;
    /** \brief The total duration of a commit. */
    public uint whole;
    /** \brief User-mode CPU time spent on GC update. */
    public uint gc_cputime;

    /** \brief Information for GC profiling.
     * \note This data is shared for all processes working with a given database and stored in LCK-file.
     *
     * Statistic is accumulated when all transactions are committed,
     * but only in libmdbx builds with the \ref MDBX_ENABLE_PROFGC option enabled.
     * The collected statistics are returned to any process when using \ref mdbx_txn_commit_ex()
     * or \ref mdbx_txn_checkpoint(), and at the same time they are reset to zero when top-level
     * transactions (not nested) are committed. */
    public gc_prof_struct gc_prof;

    public override readonly string ToString()
    {
        var sb = new StringBuilder();
        sb.AppendLine("MDBX_commit_latency {");
        sb.AppendLine($"  preparation={preparation}, gc_wallclock={gc_wallclock}, audit={audit}, write={write}");
        sb.AppendLine($"  sync={sync}, ending={ending}, whole={whole}, gc_cputime={gc_cputime}");
        sb.AppendLine("  gc_prof: {");
        sb.AppendLine($"    wloops={gc_prof.wloops}, coalescences={gc_prof.coalescences}, wipes={gc_prof.wipes}, flushes={gc_prof.flushes}, kicks={gc_prof.kicks}");
        sb.AppendLine($"    work_counter={gc_prof.work_counter}, work_rtime_monotonic={gc_prof.work_rtime_monotonic}, work_xtime_cpu={gc_prof.work_xtime_cpu}");
        sb.AppendLine($"    work_rsteps={gc_prof.work_rsteps}, work_xpages={gc_prof.work_xpages}, work_majflt={gc_prof.work_majflt}");
        sb.AppendLine($"    self_counter={gc_prof.self_counter}, self_rtime_monotonic={gc_prof.self_rtime_monotonic}, self_xtime_cpu={gc_prof.self_xtime_cpu}");
        sb.AppendLine($"    self_rsteps={gc_prof.self_rsteps}, self_xpages={gc_prof.self_xpages}, self_majflt={gc_prof.self_majflt}");
        sb.AppendLine($"    pnl_merge_work: {gc_prof.pnl_merge_work}");
        sb.AppendLine($"    pnl_merge_self: {gc_prof.pnl_merge_self}");
        sb.AppendLine($"    max_reader_lag={gc_prof.max_reader_lag}, max_retained_pages={gc_prof.max_retained_pages}");
        sb.AppendLine("  }");
        sb.Append('}');
        return sb.ToString();
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct gc_prof_struct
    {
        /** \brief The number of GC update iterations is greater than 1 if there were repeats/restarts. */
        public uint wloops;
        /** \brief The number of iterations of merging GC items. */
        public uint coalescences;
        /** \brief The number of previous reliable/stable committed points erased
         *  when working in \ref MDBX_UTTERLY_NOSYNC mode. */
        public uint wipes;
        /** \brief The number of forced commits to disk to avoid the database growth
         *  when working outside of \ref MDBX_UTTERLY_NOSYNC mode. */
        public uint flushes;
        /** \brief The number of accesses to the Handle-Slow-Readers mechanism to avoid void the database growth.
         *  \see MDBX_hsr_func */
        public uint kicks;

        /** \brief Number of slow/deep path GC search for the sake of placement user's data. */
        public uint work_counter;
        /** \brief The time "by the wall clock" spent reading and searching inside the GC for the user's data. */
        public uint work_rtime_monotonic;
        /** \brief The CPU time in user mode spent for preparing pages taken from the GC for user data,
         *  including paging ones from disk. */
        public uint work_xtime_cpu;
        /** \brief The number of search iterations inside GC when allocating pages for the sake of user's data. */
        public uint work_rsteps;
        /** \brief The number of requests to allocate page sequences for the sake of user's data. */
        public uint work_xpages;
        /** \brief The number of page faults inside the GC when allocating and preparing pages for user's data. */
        public uint work_majflt;

        /** \brief The GC's slow path execution count is for the purposes of maintaining and updating the GC itself. */
        public uint self_counter;
        /** \brief The time "by the wall clock" spent reading and searching inside the GC
         *  for the purposes of maintaining and updating the GC itself. */
        public uint self_rtime_monotonic;
        /** \brief The CPU time in user mode spent preparing pages taken from the GC for the purposes
         *  of maintaining and updating the GC itself, including swapping from disk. */
        public uint self_xtime_cpu;
        /** \brief The number of search iterations inside the GC when allocating pages for the purposes
         *  of maintaining and updating the GC itself. */
        public uint self_rsteps;
        /** \brief The number of page sequences allocation requests for the GC itself. */
        public uint self_xpages;
        /** \brief The number of page faults within the GC when allocating and preparing pages for the GC itself. */
        public uint self_majflt;
        /** \brief Metrics of the amount of work and cost of merging lists of pages. */
        public pnl_merge_struct pnl_merge_work, pnl_merge_self;
        /** \brief The maximum observed difference between the latest and oldest read MVCC-snapshots. */
        public uint max_reader_lag;
        /** \brief The maximum noticed number of pages withheld from reclaimed due to reading old MVCC-snapshots. */
        public uint max_retained_pages;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct pnl_merge_struct
    {
        public uint time;
        public ulong volume;
        public uint calls;

        public override readonly string ToString() => $"time={time}, volume={volume}, calls={calls}";
    }
}
