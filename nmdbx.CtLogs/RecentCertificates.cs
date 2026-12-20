namespace nmdbx.CtLogs;

/// <summary>Recent fingerprint lookups shared by the downloads of all logs.</summary>
internal sealed class RecentCertificates : IDisposable
{
    // Select the partition with a different word than the one NativeHashTable uses for buckets.
    // Cleaning one partition leaves the others available to concurrent downloads.
    internal const int PartitionCount = 64;
    internal const int PartitionCapacity = 16_384;
    private readonly Partition[] partitions = Enumerable.Range(0, PartitionCount).Select(_ => new Partition()).ToArray();

    // Only preparation may use a cached miss. A writer must check its own transaction.
    public bool TryGet(Fingerprint fingerprint, bool needCheck, out (ulong Id, ulong Check) stored,
        bool includeMissing = false)
        => this.partitions[fingerprint.B % PartitionCount].TryGet(fingerprint, needCheck, out stored, includeMissing);

    public void RememberMissing(Fingerprint fingerprint)
        => this.partitions[fingerprint.B % PartitionCount].Remember(fingerprint, 0, 0);

    public void ForgetMissing(Fingerprint fingerprint)
        => this.partitions[fingerprint.B % PartitionCount].ForgetMissing(fingerprint);

    public void Remember(Fingerprint fingerprint, ulong id, ulong check)
        => this.partitions[fingerprint.B % PartitionCount].Remember(fingerprint, id, check);

    public void Dispose()
    {
        foreach (var partition in this.partitions)
        {
            partition.Dispose();
        }
    }

    private sealed class Partition : IDisposable
    {
        private readonly Lock gate = new();
        private NativeHashTable<Fingerprint, (ulong Id, ulong Check, ulong Seen)>? entries;
        private ulong sequence;

        public bool TryGet(Fingerprint fingerprint, bool needCheck, out (ulong Id, ulong Check) stored,
            bool includeMissing)
        {
            lock (this.gate)
            {
                // An X.509 lookup by ID alone doesn't establish the check of a precertificate.
                if (this.entries == null || !this.entries.TryGetValue(fingerprint, out var entry)
                    || (entry.Id == 0 ? !includeMissing : needCheck && entry.Check == 0))
                {
                    stored = default;
                    return false;
                }

                entry.Seen = ++this.sequence;
                this.entries.TryUpsert(fingerprint, entry);
                stored = (entry.Id, needCheck ? entry.Check : 0);
                return true;
            }
        }

        public void Remember(Fingerprint fingerprint, ulong id, ulong check)
        {
            lock (this.gate)
            {
                this.entries ??= new(PartitionCapacity);

                // An older read snapshot can report a miss after a writer has published the ID.
                if (id == 0 && this.entries.TryGetValue(fingerprint, out _))
                {
                    return;
                }

                var entry = (id, check, ++this.sequence);
                if (this.entries.TryUpsert(fingerprint, entry))
                {
                    return;
                }

                // Unique access numbers guarantee room for at least 1/16 of a partition.
                // Recency follows processing order even when replaying old database IDs.
                this.entries.RemoveWhere(this.IsOld);
                this.entries.TryAdd(fingerprint, entry);
            }
        }

        public void ForgetMissing(Fingerprint fingerprint)
        {
            lock (this.gate)
            {
                if (this.entries != null && this.entries.TryGetValue(fingerprint, out var entry) && entry.Id == 0)
                {
                    this.entries.Remove(fingerprint);
                }
            }
        }

        private bool IsOld((ulong Id, ulong Check, ulong Seen) entry)
            => this.sequence - entry.Seen >= PartitionCapacity - PartitionCapacity / 16;

        public void Dispose()
        {
            lock (this.gate)
            {
                this.entries?.Dispose();
            }
        }
    }
}
