using MessagePack;
using nmdbx.CtLogs.Entities;
using nmdbx.Orm;

namespace nmdbx.CtLogs.Web;

internal sealed record CertificateResult(CertificateMetadata Metadata, string Fingerprint, string Type);
internal sealed record CertificatePage(ulong Total, List<CertificateResult> Items, ulong? Next);

// Skip the signed entry and precertificate byte arrays when rendering a result.
[MessagePackObject]
internal struct CertificateHeader
{
    [Key(0)] public Fingerprint Sha256 { get; set; }
    [Key(1)] public EntryFormat Format { get; set; }
}

internal static class DomainSearch
{
    internal const int PageSize = 20;

    // Read newest IDs first. Seek directly to the previous page's last ID so concurrent inserts
    // don't shift the page boundary. Only materialize the rows that will be displayed.
    internal static CertificatePage Read(Env env, string? domain, ulong? before = null)
    {
        using var txn = env.StartRead();
        var metadata = txn.Table<CertificateMetadata>();
        if (!metadata.Exists)
        {
            return new CertificatePage(0, [], null);
        }

        var index = metadata.ByDomains;
        if (domain is not null && !index.Exists)
        {
            throw new InvalidDataException("The domain index is missing. Open this database with the current ctlogs run to build it.");
        }

        using var cursor = txn.OpenCursor(domain is null ? metadata.Map : index.Map);
        ReadOnlySpan<byte> id;
        bool found;
        ulong total;
        if (domain is null)
        {
            total = metadata.Count;
            found = before is null ? cursor.ToLast(out id, out _)
                : cursor.ToKeyLesserThan(BitConverter.GetBytes(before.Value), out id, out _);
        }
        else
        {
            var key = EntityKeys.Encode(domain, stackalloc byte[EntityKeys.BufferSize]);
            if (!cursor.ToKeyExact(key, out _, out _))
            {
                return new CertificatePage(0, [], null);
            }

            total = cursor.Count();
            if (before is null)
            {
                found = cursor.ToCurrentLastMulti(out _, out id);
            }
            else if (cursor.FindMultivalue(key, BitConverter.GetBytes(before.Value), out _, out _))
            {
                found = cursor.ToCurrentPrevMulti(out _, out id);
            }
            else
            {
                return new CertificatePage(total, [], null);
            }
        }

        var logged = txn.Table<LoggedCertificate>();
        var items = new List<CertificateResult>(PageSize);
        while (found && items.Count < PageSize)
        {
            var number = id.AsUInt64();
            if (!logged.TryGetAs<ulong, CertificateHeader>(number, out var cert))
            {
                throw new InvalidDataException($"Missing logged certificate {number}.");
            }

            items.Add(new CertificateResult(metadata.Get(number), cert.Sha256.ToString(),
                cert.Format == EntryFormat.Precert ? "Precertificate" : "Certificate"));
            found = domain is null ? cursor.ToPrevious(out id, out _) : cursor.ToCurrentPrevMulti(out _, out id);
        }

        return new CertificatePage(total, items, found ? items[^1].Metadata.Id : null);
    }
}
