namespace libmdbx;

/// <summary>A slot of the reader lock table, see <see cref="Env.EnumerateReaders"/>.</summary>
/// <param name="Number">The serial number during the enumeration.</param>
/// <param name="Slot">The slot number in the reader lock table.</param>
/// <param name="ProcessId">The reader's process.</param>
/// <param name="ThreadId">The reader's thread.</param>
/// <param name="TransactionId">The ID of the transaction being read, zero if there is none.</param>
/// <param name="Lag">The number of transactions committed since the one being read.</param>
/// <param name="BytesUsed">The size of the snapshot being read.</param>
/// <param name="BytesRetained">The size of the space which can't be reused because of the reader.</param>
public readonly record struct ReaderInfo(int Number, int Slot, ulong ProcessId, ulong ThreadId, ulong TransactionId,
    ulong Lag, nuint BytesUsed, nuint BytesRetained);
