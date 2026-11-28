namespace libmdbx;

/// <summary>
/// The size limits of the database, same as <c>mdbx::env::geometry</c> of the C++ API.
/// All sizes are in bytes, <see cref="DefaultValue"/> keeps the current or the default value.
/// </summary>
public sealed record Geometry
{
    /// <summary>Means "keep the current or use the default value".</summary>
    public const nint DefaultValue = -1;

    /// <summary>Means "the minimal acceptable value".</summary>
    public const nint MinimalValue = 0;

    /// <summary>Means "the maximal acceptable value".</summary>
    public static readonly nint MaximalValue = nint.MaxValue;

    public const nint kB = 1000;
    public const nint MB = kB * 1000;
    public const nint GB = MB * 1000;
    public const long TB = (long)GB * 1000;
    public const long PB = TB * 1000;
    public const long EB = PB * 1000;

    public const nint KiB = 1024;
    public const nint MiB = KiB << 10;
    public const nint GiB = MiB << 10;
    public const long TiB = (long)GiB << 10;
    public const long PiB = TiB << 10;
    public const long EiB = PiB << 10;

    public nint SizeLower { get; set; } = DefaultValue;

    public nint SizeNow { get; set; } = DefaultValue;

    public nint SizeUpper { get; set; } = DefaultValue;

    public nint GrowthStep { get; set; } = DefaultValue;

    public nint ShrinkThreshold { get; set; } = DefaultValue;

    public nint PageSize { get; set; } = DefaultValue;

    /// <summary>Makes the database of the fixed size.</summary>
    public Geometry MakeFixed(nint size)
    {
        this.SizeLower = this.SizeNow = this.SizeUpper = size;
        this.GrowthStep = this.ShrinkThreshold = 0;
        return this;
    }

    /// <summary>Makes the database growing and shrinking between the given sizes.</summary>
    public Geometry MakeDynamic(nint lower = DefaultValue, nint upper = DefaultValue)
    {
        this.SizeNow = this.SizeLower = lower;
        this.SizeUpper = upper;
        this.GrowthStep = this.ShrinkThreshold = DefaultValue;
        return this;
    }

    public Geometry SetSizeLower(nint size)
    {
        this.SizeLower = size;
        return this;
    }

    public Geometry SetSizeNow(nint size)
    {
        this.SizeNow = size;
        return this;
    }

    public Geometry SetSizeUpper(nint size)
    {
        this.SizeUpper = size;
        return this;
    }

    public Geometry SetGrowthStep(nint step)
    {
        this.GrowthStep = step;
        return this;
    }

    public Geometry SetShrinkThreshold(nint threshold)
    {
        this.ShrinkThreshold = threshold;
        return this;
    }

    public Geometry SetPageSize(nint size)
    {
        this.PageSize = size;
        return this;
    }
}

/// <summary>The operation mode, same as <c>mdbx::env::mode</c> of the C++ API.</summary>
public enum EnvMode
{
    /// <summary><see cref="MDBX_env_flags.MDBX_RDONLY"/>.</summary>
    ReadOnly,

    /// <summary>Writing via file I/O, which allows nested transactions.</summary>
    WriteFileIo,

    /// <summary><see cref="MDBX_env_flags.MDBX_WRITEMAP"/>.</summary>
    WriteMappedIo,

    /// <summary>An alias of <see cref="WriteFileIo"/>, the mode which allows nested transactions.</summary>
    NestedTransactions = WriteFileIo,
}

/// <summary>The durability level, same as <c>mdbx::env::durability</c> of the C++ API.</summary>
public enum Durability
{
    /// <summary><see cref="MDBX_env_flags.MDBX_SYNC_DURABLE"/>.</summary>
    RobustSynchronous,

    /// <summary><see cref="MDBX_env_flags.MDBX_NOMETASYNC"/>.</summary>
    HalfSynchronousWeakLast,

    /// <summary><see cref="MDBX_env_flags.MDBX_SAFE_NOSYNC"/>.</summary>
    LazyWeakTail,

    /// <summary><see cref="MDBX_env_flags.MDBX_UTTERLY_NOSYNC"/>.</summary>
    WholeFragile,
}

/// <summary>The garbage reclaiming options, same as <c>mdbx::env::reclaiming_options</c> of the C++ API.</summary>
public readonly record struct ReclaimingOptions
{
    /// <summary><see cref="MDBX_env_flags.MDBX_LIFORECLAIM"/>.</summary>
    public bool Lifo { get; init; }

    public ReclaimingOptions SetLifo(bool value = true) => this with { Lifo = value };
}

/// <summary>The other operate options, same as <c>mdbx::env::operate_options</c> of the C++ API.</summary>
public readonly record struct OperateOptions
{
    /// <summary><see cref="MDBX_env_flags.MDBX_NOSTICKYTHREADS"/>.</summary>
    public bool NoStickyThreads { get; init; }

    /// <summary>Enables nested transactions at the cost of disabling <see cref="MDBX_env_flags.MDBX_WRITEMAP"/>.</summary>
    public bool NestedTransactions { get; init; }

    /// <summary><see cref="MDBX_env_flags.MDBX_EXCLUSIVE"/>.</summary>
    public bool Exclusive { get; init; }

    /// <summary><see cref="MDBX_env_flags.MDBX_NORDAHEAD"/>.</summary>
    public bool DisableReadahead { get; init; }

    /// <summary><see cref="MDBX_env_flags.MDBX_NOMEMINIT"/>.</summary>
    public bool DisableClearMemory { get; init; }

    /// <summary><see cref="MDBX_env_flags.MDBX_VALIDATION"/>.</summary>
    public bool EnableValidation { get; init; }

    public OperateOptions SetNoStickyThreads(bool value = true) => this with { NoStickyThreads = value };

    public OperateOptions SetNestedTransactions(bool value = true) => this with { NestedTransactions = value };

    public OperateOptions SetExclusive(bool value = true) => this with { Exclusive = value };

    public OperateOptions SetDisableReadahead(bool value = true) => this with { DisableReadahead = value };

    public OperateOptions SetDisableClearMemory(bool value = true) => this with { DisableClearMemory = value };

    public OperateOptions SetEnableValidation(bool value = true) => this with { EnableValidation = value };
}

/// <summary>
/// The parameters of operating an environment, same as <c>mdbx::env::operate_parameters</c> of the C++ API.
/// The methods change this instance and return it, so they can be chained.
/// </summary>
public sealed record OperateParameters
{
    /// <summary>The maximum number of named maps (tables), 0 means the default.</summary>
    public uint MaxMaps { get; set; }

    /// <summary>The maximum number of reader slots, 0 means the default.</summary>
    public uint MaxReaders { get; set; }

    public EnvMode Mode { get; set; } = EnvMode.WriteMappedIo;

    public Durability Durability { get; set; } = Durability.RobustSynchronous;

    public ReclaimingOptions Reclaiming { get; set; }

    public OperateOptions Options { get; set; }

    public OperateParameters SetMaxMaps(uint value)
    {
        this.MaxMaps = value;
        return this;
    }

    public OperateParameters SetMaxReaders(uint value)
    {
        this.MaxReaders = value;
        return this;
    }

    public OperateParameters SetMode(EnvMode value)
    {
        this.Mode = value;
        return this;
    }

    public OperateParameters SetDurability(Durability value)
    {
        this.Durability = value;
        return this;
    }

    public OperateParameters SetReclaiming(ReclaimingOptions value)
    {
        this.Reclaiming = value;
        return this;
    }

    public OperateParameters SetOptions(OperateOptions value)
    {
        this.Options = value;
        return this;
    }

    public OperateParameters ReadOnly() => this.SetMode(EnvMode.ReadOnly);

    public OperateParameters WriteFileIo() => this.SetMode(EnvMode.WriteFileIo);

    public OperateParameters WriteMappedIo() => this.SetMode(EnvMode.WriteMappedIo);

    public OperateParameters RobustSynchronous() => this.SetDurability(Durability.RobustSynchronous);

    public OperateParameters HalfSynchronousWeakLast() => this.SetDurability(Durability.HalfSynchronousWeakLast);

    public OperateParameters LazyWeakTail() => this.SetDurability(Durability.LazyWeakTail);

    public OperateParameters WholeFragile() => this.SetDurability(Durability.WholeFragile);

    public OperateParameters NestedTransactions(bool value = true)
        => this.SetOptions(this.Options.SetNestedTransactions(value));

    public OperateParameters Lifo(bool value = true) => this.SetReclaiming(this.Reclaiming.SetLifo(value));

    public OperateParameters NoStickyThreads(bool value = true) => this.SetOptions(this.Options.SetNoStickyThreads(value));

    public OperateParameters Exclusive(bool value = true) => this.SetOptions(this.Options.SetExclusive(value));

    public OperateParameters DisableReadahead(bool value = true) => this.SetOptions(this.Options.SetDisableReadahead(value));

    public OperateParameters DisableClearMemory(bool value = true)
        => this.SetOptions(this.Options.SetDisableClearMemory(value));

    public OperateParameters EnableValidation(bool value = true) => this.SetOptions(this.Options.SetEnableValidation(value));

    /// <summary>Converts the parameters to the flags of the C API, same as <c>make_flags()</c> of the C++ API.</summary>
    public MDBX_env_flags MakeFlags(bool accede = true, bool useSubdirectory = false)
    {
        var flags = this.Mode switch
        {
            EnvMode.ReadOnly => MDBX_env_flags.MDBX_RDONLY,
            EnvMode.WriteFileIo => MDBX_env_flags.MDBX_ENV_DEFAULTS,
            EnvMode.WriteMappedIo => MDBX_env_flags.MDBX_WRITEMAP,
            _ => throw new ArgumentException("The mode is invalid.", nameof(Mode)),
        };

        if (accede)
        {
            flags |= MDBX_env_flags.MDBX_ACCEDE;
        }

        if (!useSubdirectory)
        {
            flags |= MDBX_env_flags.MDBX_NOSUBDIR;
        }

        if (this.Options.Exclusive)
        {
            flags |= MDBX_env_flags.MDBX_EXCLUSIVE;
        }

        if (this.Options.NoStickyThreads)
        {
            flags |= MDBX_env_flags.MDBX_NOSTICKYTHREADS;
        }

        if (this.Options.DisableReadahead)
        {
            flags |= MDBX_env_flags.MDBX_NORDAHEAD;
        }

        if (this.Options.DisableClearMemory)
        {
            flags |= MDBX_env_flags.MDBX_NOMEMINIT;
        }

        if (this.Options.EnableValidation)
        {
            flags |= MDBX_env_flags.MDBX_VALIDATION;
        }

        if (this.Mode != EnvMode.ReadOnly)
        {
            if (this.Options.NestedTransactions)
            {
                flags &= ~MDBX_env_flags.MDBX_WRITEMAP;
            }

            if (this.Reclaiming.Lifo)
            {
                flags |= MDBX_env_flags.MDBX_LIFORECLAIM;
            }

            flags |= this.Durability switch
            {
                Durability.RobustSynchronous => MDBX_env_flags.MDBX_SYNC_DURABLE,
                Durability.HalfSynchronousWeakLast => MDBX_env_flags.MDBX_NOMETASYNC,
                Durability.LazyWeakTail => MDBX_env_flags.MDBX_SAFE_NOSYNC,
                Durability.WholeFragile => MDBX_env_flags.MDBX_UTTERLY_NOSYNC,
                _ => throw new ArgumentException("The durability is invalid.", nameof(Durability)),
            };
        }

        return flags;
    }
}

/// <summary>The parameters of creating a database, same as <c>mdbx::env_managed::create_parameters</c>.</summary>
public sealed record CreateParameters
{
    private Geometry geometry = new();

    public CreateParameters()
    {
    }

    private CreateParameters(CreateParameters original)
    {
        this.geometry = original.geometry with { };
        this.FileModeBits = original.FileModeBits;
        this.UseSubdirectory = original.UseSubdirectory;
    }

    public Geometry Geometry
    {
        get => this.geometry;
        set => this.geometry = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>The permissions of the created files (0640 by default), ignored on Windows.</summary>
    public UnixFileMode FileModeBits { get; set; } = Env.DefaultFileMode;

    /// <summary>Whether the database files are placed in a directory with the given path.</summary>
    public bool UseSubdirectory { get; set; }

    public CreateParameters SetGeometry(Geometry value)
    {
        this.Geometry = value;
        return this;
    }

    public CreateParameters SetFileModeBits(UnixFileMode value)
    {
        this.FileModeBits = value;
        return this;
    }

    public CreateParameters SetUseSubdirectory(bool value = true)
    {
        this.UseSubdirectory = value;
        return this;
    }
}

/// <summary>The runtime options of an environment, same as <c>mdbx::env::extra_runtime_option</c> of the C++ API.</summary>
public enum ExtraRuntimeOption
{
    MaxMaps = MDBX_option.MDBX_opt_max_db,
    MaxReaders = MDBX_option.MDBX_opt_max_readers,
    SyncBytes = MDBX_option.MDBX_opt_sync_bytes,
    SyncPeriod = MDBX_option.MDBX_opt_sync_period,
    RpAugmentLimit = MDBX_option.MDBX_opt_rp_augment_limit,
    LooseLimit = MDBX_option.MDBX_opt_loose_limit,
    DpReserveLimit = MDBX_option.MDBX_opt_dp_reserve_limit,
    DpLimit = MDBX_option.MDBX_opt_txn_dp_limit,
    DpInitial = MDBX_option.MDBX_opt_txn_dp_initial,
    SpillMaxDenominator = MDBX_option.MDBX_opt_spill_max_denominator,
    SpillMinDenominator = MDBX_option.MDBX_opt_spill_min_denominator,
    SpillParent4ChildDenominator = MDBX_option.MDBX_opt_spill_parent4child_denominator,
    MergeThresholdDot16 = MDBX_option.MDBX_opt_merge_threshold,
    WritethroughThreshold = MDBX_option.MDBX_opt_writethrough_threshold,
    PrefaultWriteEnable = MDBX_option.MDBX_opt_prefault_write_enable,
    GcTimeLimit = MDBX_option.MDBX_opt_gc_time_limit,
    PreferWafInsteadofBalance = MDBX_option.MDBX_opt_prefer_waf_insteadof_balance,
    SubpageLimit = MDBX_option.MDBX_opt_subpage_limit,
    SubpageRoomThreshold = MDBX_option.MDBX_opt_subpage_room_threshold,
    SubpageReservePrereq = MDBX_option.MDBX_opt_subpage_reserve_prereq,
    SubpageReserveLimit = MDBX_option.MDBX_opt_subpage_reserve_limit,
    SplitReserve = MDBX_option.MDBX_opt_split_reserve,
    PresyncThreshold = MDBX_option.MDBX_opt_presync_threshold,
    ShrinkRetryPeriod = MDBX_option.MDBX_opt_shrink_retry_period,
}
