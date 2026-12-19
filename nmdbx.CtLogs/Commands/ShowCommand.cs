using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using DotMake.CommandLine;
using nmdbx.CtLogs.Entities;
using nmdbx.Orm;

namespace nmdbx.CtLogs.Commands;

[CliCommand(Name = "show", Description = "Decodes a stored entry: its certificate and chain.", Parent = typeof(CtLogsCommand))]
public sealed class ShowCommand : NetworkCommand, ICliRunAsyncWithContextAndReturn
{
    [CliArgument(Description = "The number of the log, or text of its description.", Order = 0)]
    public string Log { get; set; } = null!;

    [CliArgument(Description = "The index of the entry in the log.", Order = 1, Required = true)]
    public ulong Index { get; set; }

    [CliOption(Description = "The database file.", HelpName = "path")]
    public string Db { get; set; } = "ctlogs.mdbx";

    [CliOption(Description = "Fetches the entry from the log again, and checks the stored one is the same.")]
    public bool Verify { get; set; }

    public async Task<int> RunAsync(CliContext context)
    {
        var (http, client, source) = this.Connect();
        using var _ = http;
        var (database, logArgument, index, verify, cancellationToken) = (this.Db, this.Log, this.Index, this.Verify, context.CancellationToken);

        using var store = Store.OpenForReading(database);
        CtLog log;
        CtEntry entry;
        byte[] leafBytes, tailBytes;
        int storedLength, sharedLength = 0, metadataLength = 0;
        LoggedCertificate? logged;
        CertificateMetadata? metadata = null;
        var chain = new List<byte[]>();
        using (var txn = store.Env.StartRead())
        {
            var logs = txn.Table<CtLog>();
            log = (uint.TryParse(logArgument, out var number) && logs.TryGet(number, out var byNumber) ? byNumber : null)
                ?? logs.All().FirstOrDefault(log => log.Description.Contains(logArgument, StringComparison.OrdinalIgnoreCase))
                ?? throw new ArgumentException($"No log matches \"{logArgument}\".");
            if (!txn.Table<CtEntry>().ByPosition.TryGet(CtEntry.MakePosition(log.Number, index), out var found))
            {
                Console.WriteLine($"{log.Description} has no entry {index:N0} stored: {log.FirstIndex:N0} to {log.NextIndex:N0} are.");
                return 1;
            }

            entry = found;
            (leafBytes, tailBytes, logged) = Store.ReadEntry(txn, entry);
            storedLength = Store.StoredLength(txn.Table<CtEntry>(), entry.Id);
            if (logged is not null)
            {
                sharedLength = Store.StoredLength(txn.Table<LoggedCertificate>(), logged.Id);
                var metadataTable = txn.Table<CertificateMetadata>();
                if (metadataTable.TryGet(logged.Id, out var stored))
                {
                    (metadata, metadataLength) = (stored, Store.StoredLength(metadataTable, logged.Id));
                }
            }

            var certificates = txn.Table<ChainCertificate>();
            foreach (var fingerprint in entry.Chain)
            {
                var certificate = certificates.Get(fingerprint);
                chain.Add(certificate.Der);
            }
        }

        var leaf = leafBytes.AsMemory();
        var tail = tailBytes.AsMemory();
        Console.WriteLine($"{log.Description} #{index:N0}, logged {DateTimeOffset.FromUnixTimeMilliseconds(entry.Timestamp):u}, {entry.Format}");
        Console.WriteLine($"  Leaf hash:  {Convert.ToBase64String(SHA256.HashData([0, .. leaf.Span]))}");
        Console.WriteLine($"  Stored:     {storedLength} bytes, of {leaf.Length + tail.Length + chain.Sum(c => c.Length)}"
            + (entry.Certificate is { } loggedFingerprint ? $", and {sharedLength} bytes of the logged certificate {loggedFingerprint}" : ""));
        if (entry.Format != EntryFormat.Raw)
        {
            var der = CtFormat.LeafCertificate(leaf) ?? tail;
            using var certificate = X509CertificateLoader.LoadCertificate(der.Span);
            Console.WriteLine($"  Subject:    {certificate.Subject}");
            Console.WriteLine($"  Issuer:     {certificate.Issuer}");
            Console.WriteLine($"  Serial:     {certificate.SerialNumber}");
            Console.WriteLine($"  Valid:      {certificate.NotBefore:u} to {certificate.NotAfter:u}");
            if (certificate.Extensions.OfType<X509SubjectAlternativeNameExtension>().FirstOrDefault() is { } names)
            {
                var all = names.EnumerateDnsNames().Concat(names.EnumerateIPAddresses().Select(ip => ip.ToString())).ToList();
                Console.WriteLine($"  Names:      {string.Join(", ", all.Take(8))}{(all.Count > 8 ? $" and {all.Count - 8} more" : "")}");
            }

            if (metadata is not null)
            {
                var expires = DateTimeOffset.FromUnixTimeMilliseconds(metadata.NotAfter);
                Console.WriteLine($"  Metadata:   {metadataLength} bytes: {metadata.DnsNames.Length} DNS names, "
                    + $"{metadata.IpAddresses.Length} IP addresses, valid to {expires:u}");
            }

            foreach (var der2 in chain)
            {
                using var issuer = X509CertificateLoader.LoadCertificate(der2);
                Console.WriteLine($"  Chain:      {issuer.Subject}");
            }
        }

        if (!verify)
        {
            return 0;
        }

        // The same leaf, precertificate and chain as the log serves.
        bool same;
        if (log.Kind == LogKind.Rfc6962)
        {
            using var batch = await client.GetEntriesAsync(log.Url, index, index, cancellationToken);
            var served = batch.Entries.Single();
            same = served.LeafInput.Span.SequenceEqual(leaf.Span)
                && served.ExtraData.Span.SequenceEqual(CtFormat.WriteExtraData(entry.Format, tail.Span, chain));
        }
        else
        {
            using var fetched = await source.FetchAsync(log.Url, log.Kind, index, index + 1, Math.Max(log.TreeSize, index + 1), cancellationToken);
            var served = fetched.Entries.Single();
            same = served.Leaf.Span.SequenceEqual(leaf.Span) && served.Tail.Span.SequenceEqual(tail.Span)
                && served.Chain.SequenceEqual(entry.Chain)
                && chain.Select(c => Fingerprint.Of(c)).SequenceEqual(entry.Chain);
        }

        Console.WriteLine(same ? "  Verified:   the stored entry is the one the log serves." : "  MISMATCH:   the log serves another entry.");
        return same ? 0 : 3;
    }
}
