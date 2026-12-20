using nmdbx.CtLogs.Entities;

namespace nmdbx.CtLogs.Tests;

/// <summary>The map of the IDs of the logged certificates by their fingerprints.</summary>
public class LoggedCertificateIdsTests
{
    [Test]
    public async Task The_map_has_integer_keys_and_fixed_length_sorted_values()
    {
        using var database = new TestStore();
        using var txn = database.Store.Env.StartWrite();
        using var ids = new LoggedCertificateIds(txn);
        ids.Insert(new Fingerprint(1, 2, 3, 4), 5);

        var flags = txn.GetMapFlags(ids.Map);
        await Assert.That(flags.KeyMode).IsEqualTo(KeyMode.Ordinal);
        await Assert.That(flags.ValueMode).IsEqualTo(ValueMode.MultiSamelength);
        await Assert.That(txn.Get(ids.Map, 1UL).Length).IsEqualTo(LoggedCertificateIds.ValueSize);
    }

    [Test]
    public async Task Fingerprints_with_the_same_first_8_bytes_are_values_of_one_key()
    {
        using var database = new TestStore();
        using (var txn = database.Store.Env.StartWrite())
        {
            using var ids = new LoggedCertificateIds(txn);
            ids.Insert(new Fingerprint(7, 2, 0, 0), 10);
            ids.Insert(new Fingerprint(7, 1, 0, 0), 20);
            ids.Insert(new Fingerprint(7, 3, 0, 0), 5);
            ids.Insert(new Fingerprint(8, 1, 0, 0), 30);
            txn.Commit();
        }

        using (var txn = database.Store.Env.StartRead())
        {
            using var ids = new LoggedCertificateIds(txn);
            await Assert.That(ids.Count).IsEqualTo(4UL);
            await Assert.That(txn.GetMapStat(ids.Map).ms_depth).IsGreaterThan(0u);
            await Assert.That(Find(ids, new Fingerprint(7, 1, 0, 0))).IsEqualTo(20UL);
            await Assert.That(Find(ids, new Fingerprint(7, 2, 0, 0))).IsEqualTo(10UL);
            await Assert.That(Find(ids, new Fingerprint(7, 3, 0, 0))).IsEqualTo(5UL);
            await Assert.That(Find(ids, new Fingerprint(8, 1, 0, 0))).IsEqualTo(30UL);

            // The same first 8 bytes, or the same other 24, aren't the fingerprint.
            await Assert.That(Find(ids, new Fingerprint(7, 2, 0, 1))).IsNull();
            await Assert.That(Find(ids, new Fingerprint(7, 4, 0, 0))).IsNull();
            await Assert.That(Find(ids, new Fingerprint(9, 1, 0, 0))).IsNull();
        }
    }

    [Test]
    public async Task The_same_fingerprint_and_ID_are_refused()
    {
        using var database = new TestStore();
        using var txn = database.Store.Env.StartWrite();
        using var ids = new LoggedCertificateIds(txn);
        ids.Insert(new Fingerprint(1, 2, 3, 4), 5);

        await Assert.That(() => ids.Insert(new Fingerprint(1, 2, 3, 4), 5)).Throws<KeyExistsException>();
    }

    [Test]
    public async Task A_read_only_transaction_without_the_map_finds_nothing()
    {
        using var database = new TestStore();
        using var txn = database.Store.Env.StartRead();
        using var ids = new LoggedCertificateIds(txn);

        await Assert.That(ids.Exists).IsFalse();
        await Assert.That(ids.Count).IsEqualTo(0UL);
        await Assert.That(Find(ids, new Fingerprint(1, 2, 3, 4))).IsNull();
    }

    private static ulong? Find(LoggedCertificateIds ids, Fingerprint fingerprint)
        => ids.TryGet(fingerprint, out var id) ? id : null;
}
