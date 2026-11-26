using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Text;

namespace libmdbx;

[StructLayout(LayoutKind.Sequential)]
public unsafe struct MDBX_envinfo
{
    mi_geo_struct mi_geo;

    ulong mi_mapsize;                  /**< Size of the database memory map */
    ulong mi_dxb_fsize;                /**< Current database file size */
    ulong mi_dxb_fallocated;           /**< Space allocated for the database file in a filesystem */
    ulong mi_last_pgno;                /**< Number of the last used page */
    ulong mi_recent_txnid;             /**< ID of the last committed transaction */
    ulong mi_latter_reader_txnid;      /**< ID of the last reader transaction */
    ulong mi_self_latter_reader_txnid; /**< ID of the last reader transaction of this/current process */
    fixed ulong mi_meta_txnid[3];
    fixed ulong mi_meta_sign[3];

    uint mi_maxreaders;   /**< Total reader slots in the environment */
    uint mi_numreaders;   /**< Max reader slots used in the environment */
    uint mi_dxb_pagesize; /**< Database pagesize */
    uint mi_sys_pagesize; /**< System pagesize */
    uint mi_sys_upcblk;   /**< System "Unified Page Cache" block size */
    uint mi_sys_ioblk;    /**< Filesystem I/O block size */

    /** \brief A mostly unique ID that is regenerated on each boot.

     As such it can be used to identify the local machine's current boot. MDBX
     uses such when open the database to determine whether rollback required to
     the last steady sync point or not. I.e. if current bootid is differ from the
     value within a database then the system was rebooted and all changes since
     last steady sync must be reverted for data integrity. Zeros mean that no
     relevant information is available from the system. */
    mi_bootid_struct mi_bootid;

    /** Bytes not explicitly synchronized to disk */
    ulong mi_unsync_volume;
    /** Current auto-sync threshold, see \ref mdbx_env_set_syncbytes(). */
    ulong mi_autosync_threshold;
    /** Time since entering to a "dirty" out-of-sync state in units of 1/65536 of
     * second. In other words, this is the time since the last non-steady commit
     * or zero if it was steady. */
    uint mi_since_sync_seconds16dot16;
    /** Current auto-sync period in 1/65536 of second,
     * see \ref mdbx_env_set_syncperiod(). */
    uint mi_autosync_period_seconds16dot16;
    /** Time since the last readers check in 1/65536 of second,
     * see \ref mdbx_reader_check(). */
    uint mi_since_reader_check_seconds16dot16;
    /** Current environment mode.
     * The same as \ref mdbx_env_get_flags() returns. */
    uint mi_mode;

    /** Statistics of page operations.
     * \details Overall statistics of page operations of all (running, completed
     * and aborted) transactions in the current multi-process session (since the
     * first process opened the database after everyone had previously closed it).
     */
    mi_pgop_stat_struct mi_pgop_stat;

    /* GUID of the database DXB file. */
    uint128 mi_dxbid;

    public override string ToString()
    {
        var sb = new StringBuilder();
        sb.AppendLine("MDBX_envinfo {");
        sb.AppendLine($"  mi_geo: lower={mi_geo.lower}, upper={mi_geo.upper}, current={mi_geo.current}, shrink={mi_geo.shrink}, grow={mi_geo.grow}");
        sb.AppendLine($"  mi_mapsize={mi_mapsize}, mi_dxb_fsize={mi_dxb_fsize}, mi_dxb_fallocated={mi_dxb_fallocated}, mi_last_pgno={mi_last_pgno}");
        sb.AppendLine($"  mi_recent_txnid={mi_recent_txnid}, mi_latter_reader_txnid={mi_latter_reader_txnid}, mi_self_latter_reader_txnid={mi_self_latter_reader_txnid}");

        sb.Append("  mi_meta_txnid=[");
        fixed (ulong* p = mi_meta_txnid)
        {
            for (int i = 0; i < 3; i++)
            {
                if (i != 0) sb.Append(", ");
                sb.Append(p[i]);
            }
        }
        sb.AppendLine("]");

        sb.Append("  mi_meta_sign=[");
        fixed (ulong* p = mi_meta_sign)
        {
            for (int i = 0; i < 3; i++)
            {
                if (i != 0) sb.Append(", ");
                sb.Append("0x");
                sb.Append(p[i].ToString("X"));
            }
        }
        sb.AppendLine("]");

        sb.AppendLine($"  mi_maxreaders={mi_maxreaders}, mi_numreaders={mi_numreaders}");
        sb.AppendLine($"  mi_dxb_pagesize={mi_dxb_pagesize}, mi_sys_pagesize={mi_sys_pagesize}, mi_sys_upcblk={mi_sys_upcblk}, mi_sys_ioblk={mi_sys_ioblk}");

        sb.AppendLine($"  mi_bootid.current={mi_bootid.current}");
        sb.Append("  mi_bootid.meta=[");
        for (int i = 0; i < Size3Array<uint128>.Length; i++)
        {
            if (i != 0) sb.Append(", ");
            sb.Append(mi_bootid.meta[i]);
        }
        sb.AppendLine("]");

        sb.AppendLine($"  mi_unsync_volume={mi_unsync_volume}, mi_autosync_threshold={mi_autosync_threshold}");
        sb.AppendLine($"  mi_since_sync_seconds16dot16={mi_since_sync_seconds16dot16} ({Fixed16Dot16ToSeconds(mi_since_sync_seconds16dot16):F6}s)");
        sb.AppendLine($"  mi_autosync_period_seconds16dot16={mi_autosync_period_seconds16dot16} ({Fixed16Dot16ToSeconds(mi_autosync_period_seconds16dot16):F6}s)");
        sb.AppendLine($"  mi_since_reader_check_seconds16dot16={mi_since_reader_check_seconds16dot16} ({Fixed16Dot16ToSeconds(mi_since_reader_check_seconds16dot16):F6}s)");
        sb.AppendLine($"  mi_mode=0x{mi_mode:X}");

        sb.AppendLine("  mi_pgop_stat: {");
        sb.AppendLine($"    newly={mi_pgop_stat.newly}, cow={mi_pgop_stat.cow}, clone={mi_pgop_stat.clone}, split={mi_pgop_stat.split}");
        sb.AppendLine($"    merge={mi_pgop_stat.merge}, spill={mi_pgop_stat.spill}, unspill={mi_pgop_stat.unspill}");
        sb.AppendLine($"    wops={mi_pgop_stat.wops}, prefault={mi_pgop_stat.prefault}, mincore={mi_pgop_stat.mincore}");
        sb.AppendLine($"    msync={mi_pgop_stat.msync}, fsync={mi_pgop_stat.fsync}");
        sb.AppendLine("  }");

        sb.AppendLine($"  mi_dxbid={mi_dxbid}");
        sb.Append("}");
        return sb.ToString();
    }

    private static double Fixed16Dot16ToSeconds(uint value)
        => value / 65536.0;

    [StructLayout(LayoutKind.Sequential)]
    public struct mi_geo_struct
    {
        public ulong lower;   /**< Lower limit for datafile size */
        public ulong upper;   /**< Upper limit for datafile size */
        public ulong current; /**< Current datafile size */
        public ulong shrink;  /**< Shrink threshold for datafile */
        public ulong grow;    /**< Growth step for datafile */
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct mi_bootid_struct
    {
        public uint128 current;
        public Size3Array<uint128> meta;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct Size3Array<TheElementType>
        where TheElementType : struct
    {
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct TheStorageStruct
        {
            private TheElementType __n0, __n1, __n2;
        }

        private TheStorageStruct _storage;

        [UnscopedRef]
        private Span<TheElementType> Span => MemoryMarshal.Cast<TheStorageStruct, TheElementType>(new Span<TheStorageStruct>(ref _storage));

        public const int Length = 3;

        public int Count => Length;

        public ref TheElementType this[Index idx] => ref Span[idx];

        [UnscopedRef]
        public Span<TheElementType>.Enumerator GetEnumerator() => Span.GetEnumerator();
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct mi_pgop_stat_struct
    {
        public ulong newly;    /**< Quantity of a new pages added */
        public ulong cow;      /**< Quantity of pages copied for update */
        public ulong clone;    /**< Quantity of parent's dirty pages clones
                        for nested transactions */
        public ulong split;    /**< Page splits */
        public ulong merge;    /**< Page merges */
        public ulong spill;    /**< Quantity of spilled dirty pages */
        public ulong unspill;  /**< Quantity of unspilled/reloaded pages */
        public ulong wops;     /**< Number of explicit write operations (not a pages)
                        to a disk */
        public ulong prefault; /**< Number of prefault write operations (not a pages) */
        public ulong mincore;  /**< Number of mincore() calls */
        public ulong msync;    /**< Number of explicit msync-to-disk operations (not a pages) */
        public ulong fsync;    /**< Number of explicit fsync-to-disk operations (not a pages) */
    }

    // Can't be replaced with the built-in System.UInt128: LibraryImport refuses to marshal it
    // in `out MDBX_envinfo` (SYSLIB1051) unless runtime marshalling is disabled, which in turn breaks
    // delegates with `in` parameters (MDBX_table_enum_func). UInt128 is also 16-byte aligned,
    // while the native fields are pairs of uint64_t.
    [StructLayout(LayoutKind.Sequential)]
    public struct uint128
    {
        public ulong x;
        public ulong y;

        // x is the lower half, as in the little-endian in-memory layout of a 128-bit value.
        public static implicit operator UInt128(uint128 value) => new(upper: value.y, lower: value.x);

        public override string ToString() => $"0x{x:X16}{y:X16}";
    }
};
