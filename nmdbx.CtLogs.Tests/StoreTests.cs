using nmdbx.CtLogs.Entities;
using nmdbx.Orm;

namespace nmdbx.CtLogs.Tests;

/// <summary>How the store refers entries to their logged certificates: by the ID of the logged certificate.</summary>
public class StoreTests
{
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task A_new_store_has_pages_of_64_KB_and_the_requested_durability(bool sync)
    {
        using var database = new TestStore(sync);
        var env = database.Store.Env;
        using (var txn = env.StartRead())
        {
            await Assert.That(env.GetStat(txn).ms_psize).IsEqualTo(64u * 1024);
        }

        await Assert.That(env.GetFlags().HasFlag(MDBX_env_flags.MDBX_SAFE_NOSYNC)).IsEqualTo(!sync);
        if (sync)
        {
            await Assert.That(env.GetFlags().HasFlag(MDBX_env_flags.MDBX_NOMETASYNC)).IsFalse();
        }
        await Assert.That(env.GetSyncPeriod()).IsEqualTo(TimeSpan.Zero);
    }

    [Test]
    public async Task A_new_store_records_format_5_and_a_format_4_database_cannot_be_opened()
    {
        var directory = Directory.CreateTempSubdirectory("ctlogs-tests-");
        var path = Path.Combine(directory.FullName, "ctlogs.mdbx");
        try
        {
            using (var store = Store.OpenForWriting(path, sync: true))
            {
                using var txn = store.Env.StartWrite();
                var formats = txn.Table<StoreFormat>();
                await Assert.That(formats.Get(1u).Version).IsEqualTo(5);
                formats.Upsert(new StoreFormat { Id = 1, Version = 4 });
                txn.Commit();
            }

            await Assert.That(() => { using var store = Store.OpenForReading(path); }).Throws<StoreFormatException>();
            await Assert.That(() => { using var store = Store.OpenForWriting(path, sync: true); }).Throws<StoreFormatException>();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Test]
    public async Task Each_domain_finds_all_certificates_listing_it_once()
    {
        using var database = new TestStore();
        var log = await database.AddLogAsync("a");
        var first = Certificate(1);
        var second = Precertificate(2, check: 7);
        var other = Certificate(3);
        var unparsed = Certificate(4);
        await database.Store.AppendAsync(log, 0, 4,
            [Entry(log, 0, first), Entry(log, 1, second), Entry(log, 2, other), Entry(log, 3, unparsed)],
            new Dictionary<Fingerprint, NewLoggedCertificate>
            {
                [first.Sha256] = new(first, new CertificateMetadata
                {
                    Subject = "CN=unused.example",
                    DnsNames = ["www.example.com", "Example.com", "example.com."],
                }),
                [second.Sha256] = new(second, new CertificateMetadata { DnsNames = ["example.com", "*.example.org"] }),
                [other.Sha256] = new(other, new CertificateMetadata { Subject = "CN=Example Company" }),
                [unparsed.Sha256] = new(unparsed, null),
            }, new Dictionary<Fingerprint, byte[]>(), 0, CancellationToken.None);

        using var txn = database.Store.Env.StartRead();
        var index = txn.Table<CertificateMetadata>().ByDomains;
        await Assert.That(index.Count).IsEqualTo(4UL);
        await Assert.That(Store.FindCertificatesByDomain(txn, "EXAMPLE.COM.").Select(metadata => metadata.Id))
            .IsEquivalentTo(new[] { first.Id, second.Id });
        await Assert.That(index.Get("www.example.com").DnsNames[1]).IsEqualTo("Example.com");
        await Assert.That(index.Get("*.example.org").Id).IsEqualTo(second.Id);
        await Assert.That(index.Contains("unused.example")).IsFalse();
        await Assert.That(index.Contains("example.org")).IsFalse();
    }

    [Test]
    public async Task Indexing_normalized_domains_reuses_the_array_and_preserves_the_original_DNS_names()
    {
        var metadata = new CertificateMetadata { DnsNames = ["example.com", "*.example.org"] };
        await Assert.That(ReferenceEquals(metadata.Domains, metadata.DnsNames)).IsTrue();

        metadata.DnsNames = ["Example.com.", "", ".", "*.Example.org"];
        await Assert.That(metadata.Domains).IsEquivalentTo(new[] { "example.com", "*.example.org" });
        await Assert.That(metadata.DnsNames[0]).IsEqualTo("Example.com.");
    }

    [Test]
    public async Task The_common_name_fallback_handles_plain_and_quoted_subjects()
    {
        var metadata = new CertificateMetadata { Subject = "CN=*.Example.com" };
        await Assert.That(metadata.Domains.Single()).IsEqualTo("*.example.com");
        metadata.Subject = "O=\"Example, Inc.\", CN=www.Example.com";
        await Assert.That(metadata.Domains.Single()).IsEqualTo("www.example.com");
        metadata.Subject = "CN=\"example.com, Inc.\"";
        await Assert.That(metadata.Domains).IsEmpty();
    }

    [Test]
    public async Task Opening_for_writing_indexes_stored_DNS_names_and_falls_back_to_the_common_name()
    {
        var directory = Directory.CreateTempSubdirectory("ctlogs-tests-");
        var path = Path.Combine(directory.FullName, "ctlogs.mdbx");
        try
        {
            using (var store = Store.OpenForWriting(path, sync: true))
            {
                using var txn = store.Env.StartWrite();
                var metadata = txn.Table<CertificateMetadata>();
                metadata.Insert(new CertificateMetadata { Id = 42, Subject = "CN=Example.com, O=Example" });
                metadata.Insert(new CertificateMetadata { Id = 43, DnsNames = ["www.example.com", "example.com"] });
                txn.Commit();

                // A format 5 database from before the domain index.
                using var drop = store.Env.StartWrite();
                drop.DropMap(drop.OpenMapAccede("certificate_metadata.Domains"));
                drop.Commit();
            }

            using var reopened = Store.OpenForWriting(path, sync: true);
            using var read = reopened.Env.StartRead();
            await Assert.That(Store.FindCertificatesByDomain(read, "example.com").Select(metadata => metadata.Id))
                .IsEquivalentTo(new[] { 42UL, 43UL });
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Test]
    public async Task An_entry_refers_to_its_new_logged_certificate_by_its_ID()
    {
        using var database = new TestStore();
        var log = await database.AddLogAsync("a");
        var certificate = Certificate(1);
        var other = Certificate(2);

        await database.AppendAsync(log, 0, [Entry(log, 0, certificate), Entry(log, 1, other), Entry(log, 2, certificate)],
            [certificate, other]);

        using var txn = database.Store.Env.StartRead();
        var entries = txn.Table<CtEntry>().All().ToList();
        var ids = txn.Table<LoggedCertificate>().All().ToDictionary(stored => stored.Sha256, stored => stored.Id);
        await Assert.That(ids.Count).IsEqualTo(2);
        await Assert.That(entries.Select(entry => entry.CertificateId))
            .IsEquivalentTo(new ulong?[] { ids[certificate.Sha256], ids[other.Sha256], ids[certificate.Sha256] });

        var (leaf, tail, logged) = Store.ReadEntry(txn, entries[1]);
        await Assert.That(logged!.Sha256).IsEqualTo(other.Sha256);
        await Assert.That(leaf).IsEquivalentTo(CtFormat.JoinLeaf(EntryFormat.X509, 1, other.SignedEntry, [1]));
        await Assert.That(tail).IsEmpty();
    }

    [Test]
    public async Task Entries_of_another_log_refer_to_a_logged_certificate_found_stored()
    {
        using var database = new TestStore();
        var (a, b) = (await database.AddLogAsync("a"), await database.AddLogAsync("b"));
        var certificate = Certificate(1);
        await database.AppendAsync(a, 0, [Entry(a, 0, certificate)], [certificate]);

        var found = database.Store.FindLoggedCertificates([(certificate.Sha256, EntryFormat.X509), (Certificate(2).Sha256, EntryFormat.X509)]);
        await Assert.That(found.Count).IsEqualTo(1);
        var (id, check) = found[certificate.Sha256];
        await Assert.That(check).IsEqualTo(0UL);

        var entry = Entry(b, 0, certificate);
        (entry.CertificateId, entry.NewCertificate) = (id, null);
        await database.AppendAsync(b, 0, [entry], []);

        using var txn = database.Store.Env.StartRead();
        var logged = Store.ReadEntry(txn, txn.Table<CtEntry>().ByPosition.Get(CtEntry.MakePosition(b, 0))).Certificate;
        await Assert.That(logged!.Id).IsEqualTo(id);
        await Assert.That(txn.Table<LoggedCertificate>().Count).IsEqualTo(1UL);
    }

    [Test]
    public async Task A_logged_certificate_another_log_stored_meanwhile_is_referred_to_not_stored_again()
    {
        using var database = new TestStore();
        var (a, b) = (await database.AddLogAsync("a"), await database.AddLogAsync("b"));

        // Both prepared before either is stored, so both bring the logged certificate.
        var certificate = Certificate(1);
        await database.AppendAsync(a, 0, [Entry(a, 0, certificate)], [certificate]);
        await database.AppendAsync(b, 0, [Entry(b, 0, certificate)], [Certificate(1)]);

        using var txn = database.Store.Env.StartRead();
        var logged = txn.Table<LoggedCertificate>().All().ToList();
        await Assert.That(logged.Count).IsEqualTo(1);
        await Assert.That(txn.Table<CtEntry>().All().Select(entry => entry.CertificateId))
            .IsEquivalentTo(new ulong?[] { logged[0].Id, logged[0].Id });
    }

    [Test]
    public async Task The_ID_and_check_of_a_stored_precertificate_are_found()
    {
        using var database = new TestStore();
        var log = await database.AddLogAsync("a");
        var precertificate = Precertificate(1, check: 7);
        await database.AppendAsync(log, 0, [Entry(log, 0, precertificate)], [precertificate]);

        var found = database.Store.FindLoggedCertificates([(precertificate.Sha256, EntryFormat.Precert)]);

        await Assert.That(found[precertificate.Sha256]).IsEqualTo((precertificate.Id, 7UL));
        using var txn = database.Store.Env.StartRead();
        var (_, tail, _) = Store.ReadEntry(txn, txn.Table<CtEntry>().Get(1UL));
        await Assert.That(tail).IsEquivalentTo(precertificate.Precertificate);
    }

    [Test]
    public async Task An_evicted_precertificate_is_resolved_from_the_database_and_cached_again()
    {
        using var database = new TestStore();
        var store = database.Store;
        var recent = store.Recent!;
        var log = await database.AddLogAsync("a");
        var certificate = Precertificate(1, check: 7);
        var fingerprint = certificate.Sha256;
        await database.AppendAsync(log, 0, [Entry(log, 0, certificate)], [certificate]);
        await Assert.That(recent.TryGet(fingerprint, true, out var committed)).IsTrue();
        await Assert.That(committed).IsEqualTo((certificate.Id, 7UL));

        // Same partition, enough processed certificates to force a cleanup.
        for (ulong i = 1; i <= RecentCertificates.PartitionCapacity; i++)
        {
            recent.Remember(new Fingerprint(i, fingerprint.B, 0, 0), i, 0);
        }

        await Assert.That(recent.TryGet(fingerprint, true, out _)).IsFalse();
        var found = store.FindLoggedCertificates([(fingerprint, EntryFormat.Precert)]);
        await Assert.That(found[fingerprint]).IsEqualTo(committed);
        await Assert.That(recent.TryGet(fingerprint, true, out var cached)).IsTrue();
        await Assert.That(cached).IsEqualTo(committed);
    }

    [Test]
    public async Task Preparation_reuses_a_miss_without_returning_ID_zero_and_commit_replaces_it()
    {
        using var database = new TestStore();
        var log = await database.AddLogAsync("a");
        var certificate = Precertificate(1, check: 7);
        var key = certificate.Sha256;
        var cache = database.Store.Recent!;
        await Assert.That(database.Store.FindLoggedCertificates([(key, EntryFormat.Precert)]).Count).IsEqualTo(0);
        await Assert.That(cache.TryGet(key, true, out var missing, includeMissing: true)).IsTrue();
        await Assert.That(missing.Id).IsEqualTo(0UL);
        await Assert.That(cache.TryGet(key, false, out _)).IsFalse();
        await Assert.That(cache.TryGet(key, true, out _)).IsFalse();
        await Assert.That(database.Store.FindLoggedCertificates([(key, EntryFormat.Precert)]).Count).IsEqualTo(0);

        await database.AppendAsync(log, 0, [Entry(log, 0, certificate)], [certificate]);
        await Assert.That(cache.TryGet(key, true, out var committed)).IsTrue();
        await Assert.That(committed).IsEqualTo((certificate.Id, 7UL));
        var found = database.Store.FindLoggedCertificates([(key, EntryFormat.Precert)]);
        await Assert.That(found[key]).IsEqualTo(committed);
    }

    [Test]
    public async Task A_conflicting_precertificate_does_not_leave_a_cached_miss_for_the_retry()
    {
        using var database = new TestStore();
        var log = await database.AddLogAsync("a");
        var stored = Precertificate(1, check: 7);
        var other = Precertificate(1, check: 8);
        database.Store.FindLoggedCertificates([(stored.Sha256, EntryFormat.Precert)]);
        InsertOutsideCache(database.Store, stored);

        await Assert.That(() => database.AppendAsync(log, 0, [Entry(log, 0, other)], [other])).Throws<InvalidDataException>();
        var retry = database.Store.FindLoggedCertificates([(other.Sha256, EntryFormat.Precert)]);
        await Assert.That(retry[other.Sha256]).IsEqualTo((stored.Id, 7UL));
    }

    [Test]
    public async Task Writer_rechecks_a_cached_miss_against_its_transaction()
    {
        using var database = new TestStore();
        var log = await database.AddLogAsync("a");
        var certificate = Certificate(1);
        database.Store.FindLoggedCertificates([(certificate.Sha256, EntryFormat.X509)]);

        InsertOutsideCache(database.Store, certificate);

        var prepared = Certificate(1);
        var entry = Entry(log, 0, prepared);
        await database.AppendAsync(log, 0, [entry], [prepared]);
        await Assert.That(entry.CertificateId).IsEqualTo((ulong?)certificate.Id);
        await Assert.That(database.Store.Recent!.TryGet(certificate.Sha256, false, out var cached)).IsTrue();
        await Assert.That(cached.Id).IsEqualTo(certificate.Id);
        using var read = database.Store.Env.StartRead();
        await Assert.That(read.Table<LoggedCertificate>().Count).IsEqualTo(1UL);
    }

    [Test]
    public async Task A_failed_append_does_not_publish_the_ID_of_an_uncommitted_certificate()
    {
        using var database = new TestStore();
        var log = await database.AddLogAsync("a");
        var aborted = Certificate(1);
        var other = Certificate(2);
        database.Store.FindLoggedCertificates([(aborted.Sha256, EntryFormat.X509)]);
        await Assert.That(() => database.AppendAsync(log, 0, [Entry(log, 0, other)], [aborted]))
            .Throws<InvalidOperationException>();

        await database.AppendAsync(log, 0, [Entry(log, 0, other)], [other]);
        var found = database.Store.FindLoggedCertificates([(aborted.Sha256, EntryFormat.X509), (other.Sha256, EntryFormat.X509)]);
        await Assert.That(found.Count).IsEqualTo(1);
        await Assert.That(found[other.Sha256].Id).IsEqualTo(other.Id);

        var retry = Certificate(1);
        await database.AppendAsync(log, 1, [Entry(log, 1, retry)], [retry]);
        await Assert.That(database.Store.Recent!.TryGet(retry.Sha256, false, out var cached)).IsTrue();
        await Assert.That(cached.Id).IsEqualTo(retry.Id);
    }

    [Test]
    public async Task A_precertificate_another_log_stored_with_another_signed_entry_fails_the_append()
    {
        using var database = new TestStore();
        var (a, b) = (await database.AddLogAsync("a"), await database.AddLogAsync("b"));
        await database.AppendAsync(a, 0, [Entry(a, 0, Precertificate(1, check: 7))], [Precertificate(1, check: 7)]);

        var other = Precertificate(1, check: 8);
        await Assert.That(() => database.AppendAsync(b, 0, [Entry(b, 0, other)], [other])).Throws<InvalidDataException>();

        using var txn = database.Store.Env.StartRead();
        await Assert.That(txn.Table<CtEntry>().Count).IsEqualTo(1UL);
    }

    [Test]
    public async Task An_entry_with_a_payload_of_its_own_has_no_logged_certificate()
    {
        using var database = new TestStore();
        var log = await database.AddLogAsync("a");
        var entry = new CtEntry { Position = CtEntry.MakePosition(log, 0), Format = EntryFormat.Raw, Leaf = [1, 2], Tail = [3] };
        await database.AppendAsync(log, 0, [entry], []);

        using var txn = database.Store.Env.StartRead();
        var stored = txn.Table<CtEntry>().Get(1UL);
        await Assert.That(stored.CertificateId).IsNull();
        var (leaf, tail, logged) = Store.ReadEntry(txn, stored);
        await Assert.That(leaf).IsEquivalentTo(new byte[] { 1, 2 });
        await Assert.That(tail).IsEquivalentTo(new byte[] { 3 });
        await Assert.That(logged).IsNull();
    }

    // Simulate a commit which hasn't published its ID to this cache.
    private static void InsertOutsideCache(Store store, LoggedCertificate certificate)
    {
        using var write = store.Env.StartWrite();
        write.Table<LoggedCertificate>().Insert(certificate);
        using (var ids = new LoggedCertificateIds(write))
        {
            ids.Insert(certificate.Sha256, certificate.Id);
        }

        write.Commit();
    }

    private static LoggedCertificate Certificate(byte seed)
    {
        var der = Enumerable.Repeat(seed, 40).ToArray();
        return new LoggedCertificate
        {
            Sha256 = Fingerprint.Of(der),
            Format = EntryFormat.X509,
            SignedEntry = [0, 0, (byte)der.Length, .. der],
        };
    }

    private static LoggedCertificate Precertificate(byte seed, ulong check)
    {
        var der = Enumerable.Repeat(seed, 40).ToArray();
        return new LoggedCertificate
        {
            Sha256 = Fingerprint.Of(der),
            Format = EntryFormat.Precert,
            Check = check,
            SignedEntry = [.. Enumerable.Repeat((byte)check, 32), 0, 0, 4, 9, 9, 9, 9],
            Precertificate = der,
        };
    }

    /// <summary>An entry prepared with a logged certificate which wasn't stored yet.</summary>
    private static CtEntry Entry(uint log, ulong index, LoggedCertificate certificate) => new()
    {
        Position = CtEntry.MakePosition(log, index),
        Timestamp = (long)index,
        Format = certificate.Format,
        NewCertificate = certificate.Sha256,
        Extensions = [1],
    };
}
