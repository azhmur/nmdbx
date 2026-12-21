using nmdbx.CtLogs.Entities;
using nmdbx.CtLogs.Web;
using nmdbx.Orm;

namespace nmdbx.CtLogs.Tests;

public class DatabaseMonitorTests
{
    [Test]
    public async Task Monitoring_and_search_share_one_read_only_environment()
    {
        var directory = Directory.CreateTempSubdirectory("ctlogs-web-");
        var path = Path.Combine(directory.FullName, "ctlogs.mdbx");
        try
        {
            using var database = new ReadDatabase(path);
            await Assert.That(() => database.Read(env => env.GetFlags())).Throws<FileNotFoundException>();
            using (Store.OpenForWriting(path, sync: true)) { }

            var handle = database.Read(env => env.Handle);
            var sample = database.Read(env => DatabaseMonitor.Read(env, null));
            var page = database.Read(env => DomainSearch.Read(env, "example.com"));
            await Assert.That(page.Total).IsEqualTo(0UL);
            await Assert.That(database.Read(env => env.GetFlags()).HasFlag(MDBX_env_flags.MDBX_RDONLY)).IsTrue();
            await Assert.That(database.Read(env => ReferenceEquals(env.Handle, handle))).IsTrue();
            await Assert.That(ReferenceEquals(sample, database.Read(env => DatabaseMonitor.Read(env, sample)))).IsTrue();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Test]
    public async Task A_mapping_failure_reopens_once_and_retries_the_read()
    {
        var directory = Directory.CreateTempSubdirectory("ctlogs-web-");
        var path = Path.Combine(directory.FullName, "ctlogs.mdbx");
        try
        {
            using (Store.OpenForWriting(path, sync: true)) { }
            using var database = new ReadDatabase(path);
            var original = database.Read(env => env.Handle);
            var attempts = 0;
            var sample = database.Read(env =>
            {
                if (++attempts == 1)
                {
                    throw new DbUnableExtendException(MDBX_error.MDBX_UNABLE_EXTEND_MAPSIZE, "Writer grew the file");
                }

                return DatabaseMonitor.Read(env, null);
            });
            await Assert.That(attempts).IsEqualTo(2);
            await Assert.That(original.IsClosed).IsTrue();
            await Assert.That(sample.Format).IsEqualTo(Store.FormatVersion);
            var replacement = database.Read(env => env.Handle);
            await Assert.That(database.Read(env => DomainSearch.Read(env, null)).Total).IsEqualTo(0UL);
            await Assert.That(replacement.IsClosed).IsFalse();

            attempts = 0;
            await Assert.That(() => database.Read<int>(_ =>
            {
                attempts++;
                throw new DbUnableExtendException(MDBX_error.MDBX_UNABLE_EXTEND_MAPSIZE, "Persistent failure");
            })).Throws<DbUnableExtendException>();
            await Assert.That(attempts).IsEqualTo(2);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Test]
    public async Task Domain_search_pages_back_from_the_last_ID_even_after_another_commit()
    {
        using var database = new TestStore();
        var env = database.Store.Env;
        void Insert(int count)
        {
            using var write = env.StartWrite();
            var logged = write.Table<LoggedCertificate>();
            var metadata = write.Table<CertificateMetadata>();
            for (var i = 0; i < count; i++)
            {
                var cert = new LoggedCertificate { Sha256 = Fingerprint.Of(BitConverter.GetBytes(logged.Count)) };
                logged.Insert(cert);
                metadata.Insert(new CertificateMetadata
                {
                    Id = cert.Id, DnsNames = cert.Id == 2 ? ["*.example.com"] : ["Example.com.", "example.com"],
                });
            }
            write.Commit();
        }

        Insert(DomainSearch.PageSize + 2);
        var first = DomainSearch.Read(env, "example.com");
        await Assert.That(first.Total).IsEqualTo((ulong)DomainSearch.PageSize + 1);
        await Assert.That(first.Items.Count).IsEqualTo(DomainSearch.PageSize);
        await Assert.That(first.Next).IsEqualTo(3UL);
        Insert(1);
        var last = DomainSearch.Read(env, "example.com", first.Next);
        await Assert.That(last.Items.Single().Metadata.Id).IsEqualTo(1UL);
        await Assert.That(last.Next).IsNull();
        await Assert.That(DomainSearch.Read(env, "*.example.com").Items.Single().Metadata.Id).IsEqualTo(2UL);
        await Assert.That(DomainSearch.Read(env, "www.example.com").Items).IsEmpty();
        var recent = DomainSearch.Read(env, null);
        await Assert.That(recent.Items[0].Metadata.Id).IsEqualTo((ulong)DomainSearch.PageSize + 3);
        await Assert.That(DomainSearch.Read(env, null, recent.Next).Items.Count).IsEqualTo(3);
    }

    [Test]
    public async Task A_snapshot_changes_only_after_commit_and_includes_new_tables()
    {
        using var database = new TestStore();
        var env = database.Store.Env;
        var number = await database.AddLogAsync("a");
        var empty = DatabaseMonitor.Read(env, null);
        await Assert.That(empty.Entries).IsEqualTo(0UL);
        await Assert.That(ReferenceEquals(empty, DatabaseMonitor.Read(env, empty))).IsTrue();

        var entry = new CtEntry { Position = CtEntry.MakePosition(number, 0), Format = EntryFormat.Raw };
        await database.Store.AppendAsync(number, 0, 5, [entry], new Dictionary<Fingerprint, NewLoggedCertificate>(),
            new Dictionary<Fingerprint, byte[]>(), 123, CancellationToken.None);
        var committed = DatabaseMonitor.Read(env, empty);
        await Assert.That(committed.Entries).IsEqualTo(1UL);
        await Assert.That(committed.Logs.Single().Entries).IsEqualTo(1UL);
        await Assert.That(committed.Logs.Single().Behind).IsEqualTo(4UL);
        await Assert.That(committed.Logs.Single().RawBytes).IsEqualTo(123UL);
        await Assert.That(committed.Storage.Values.Sum(bytes => (long)bytes)).IsEqualTo(database.Store.PageBytes());

        using (var write = env.StartWrite())
        {
            write.Table<CtEntry>().Insert(new CtEntry { Position = CtEntry.MakePosition(number, 1) });
            // Abort the transaction.
        }

        await Assert.That(DatabaseMonitor.Read(env, null).Entries).IsEqualTo(1UL);
        await Assert.That(empty.Logs.Single().Entries).IsEqualTo(0UL);
    }

    [Test]
    public async Task An_incompatible_database_is_rejected()
    {
        using var database = new TestStore();
        var env = database.Store.Env;
        using (var write = env.StartWrite())
        {
            write.Table<StoreFormat>().Update(new StoreFormat { Id = 1, Version = Store.FormatVersion - 1 });
            write.Commit();
        }

        await Assert.That(() => DatabaseMonitor.Read(env, null)).Throws<InvalidDataException>();
    }
}
