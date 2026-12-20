using nmdbx.CtLogs.Entities;

namespace nmdbx.CtLogs.Tests;

public class RecentCertificatesTests
{
    [Test]
    public async Task An_old_snapshot_cannot_replace_a_committed_ID_with_a_miss()
    {
        using var cache = new RecentCertificates();
        var key = new Fingerprint(1, 2, 3, 4);
        cache.RememberMissing(key);
        cache.Remember(key, 42, 7);
        cache.RememberMissing(key);

        await Assert.That(cache.TryGet(key, true, out var result, includeMissing: true)).IsTrue();
        await Assert.That(result).IsEqualTo((42UL, 7UL));
    }

    [Test]
    public async Task Cleanup_keeps_recently_used_fingerprints_even_when_their_IDs_are_old()
    {
        using var cache = new RecentCertificates();
        var hot = new Fingerprint(0, 0, 1, 0);
        var cold = new Fingerprint(0, 0, 2, 0);
        var missing = new Fingerprint(0, 0, 3, 0);
        cache.Remember(hot, 1, 7);
        cache.Remember(cold, 2, 8);
        cache.RememberMissing(missing);
        for (ulong i = 4; i <= RecentCertificates.PartitionCapacity; i++)
        {
            cache.Remember(new Fingerprint(i, 0, 0, 0), i, 0);
        }

        await Assert.That(cache.TryGet(hot, false, out var x509)).IsTrue();
        await Assert.That(x509).IsEqualTo((1UL, 0UL));
        var next = new Fingerprint(0, 0, 4, 0);
        cache.Remember(next, 3, 0);
        await Assert.That(cache.TryGet(cold, true, out _)).IsFalse();
        await Assert.That(cache.TryGet(missing, false, out _, includeMissing: true)).IsFalse();
        await Assert.That(cache.TryGet(hot, true, out var precert)).IsTrue();
        await Assert.That(precert).IsEqualTo((1UL, 7UL));
        await Assert.That(cache.TryGet(next, false, out _)).IsTrue();
        await Assert.That(cache.TryGet(next, true, out _)).IsFalse();
    }

    [Test]
    public async Task A_full_cache_reclaims_space_in_every_partition_and_serves_a_batch()
    {
        using var database = new TestStore();
        var store = database.Store;
        var recent = store.Recent!;
        var batch = new List<(Fingerprint, EntryFormat)>();
        for (ulong partition = 0; partition < RecentCertificates.PartitionCount; partition++)
        {
            for (ulong i = 0; i < RecentCertificates.PartitionCapacity; i++)
            {
                recent.Remember(new Fingerprint(i, partition, 0, 0), i + 1, 0);
            }

            var latest = new Fingerprint(0, partition, 1, 0);
            recent.Remember(latest, partition + 1, 7);
            batch.Add((latest, EntryFormat.Precert));
            await Assert.That(recent.TryGet(new Fingerprint(0, partition, 0, 0), false, out _)).IsFalse();
        }

        // The empty database can't supply any of these results.
        var found = store.FindLoggedCertificates(batch);
        await Assert.That(found.Count).IsEqualTo(batch.Count);
        foreach (var (fingerprint, _) in batch)
        {
            await Assert.That(found[fingerprint]).IsEqualTo((fingerprint.B + 1, 7UL));
        }
    }

    [Test]
    public void Concurrent_downloads_share_a_partition_during_repeated_cleanup()
    {
        using var cache = new RecentCertificates();
        Parallel.For(0, 8, worker =>
        {
            for (ulong i = 1; i <= 5_000; i++)
            {
                var key = new Fingerprint(i, 0, (ulong)worker, 0);
                cache.Remember(key, i, (ulong)worker + 1);
                // A delayed worker may find its entry evicted but must never see another entry.
                if (cache.TryGet(key, true, out var stored) && stored != (i, (ulong)worker + 1))
                {
                    throw new InvalidOperationException("Incorrect cached certificate.");
                }
            }
        });
    }
}
