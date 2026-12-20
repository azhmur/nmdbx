using nmdbx.CtLogs.Entities;
using nmdbx.Orm;

namespace nmdbx.CtLogs.Tests;

/// <summary>A store in its own temporary directory, so tests can run in parallel.</summary>
internal sealed class TestStore : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("ctlogs-tests-");

    public TestStore(bool sync = true) => this.Store = Store.OpenForWriting(Path.Combine(this.directory.FullName, "ctlogs.mdbx"), sync);

    public Store Store { get; }

    public Task<uint> AddLogAsync(string name) => this.Store.WriteAsync(txn =>
    {
        var log = new CtLog { LogId = name, Description = name, Started = true };
        txn.Table<CtLog>().Insert(log);
        return log.Number;
    }, CancellationToken.None);

    public Task AppendAsync(uint log, ulong start, CtEntry[] entries, LoggedCertificate[] certificates)
        => this.Store.AppendAsync(log, start, start + (ulong)entries.Length, entries,
            certificates.ToDictionary(certificate => certificate.Sha256, certificate => new NewLoggedCertificate(certificate, null)),
            new Dictionary<Fingerprint, byte[]>(), 0, CancellationToken.None);

    public void Dispose()
    {
        this.Store.Dispose();
        this.directory.Delete(recursive: true);
    }
}
