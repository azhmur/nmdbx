using MessagePack;
using nmdbx.Orm;

namespace nmdbx.CtLogs.Entities;

/// <summary>
/// What a <see cref="LoggedCertificate"/> says, parsed from its certificate or precertificate when it's stored: its
/// names, its issuer and its validity.
/// </summary>
/// <remarks>
/// <para>
/// Keyed by the ID of the logged certificate, so it's appended in the same order, at the end of the table. A logged
/// certificate has none if its certificate couldn't be parsed.
/// </para>
/// <para>
/// Compressed with a dictionary of its own, which nmdbx.Orm builds from the first ones: the issuers and the shapes of
/// the names repeat from one certificate to the next, as text, which the dictionary of the certificates doesn't hold.
/// </para>
/// </remarks>
[NmdbxEntity("certificate_metadata", Compressed = true)]
[MessagePackObject]
public partial class CertificateMetadata
{
    /// <summary>The <see cref="LoggedCertificate.Id"/> of the logged certificate.</summary>
    [IgnoreMember, NmdbxPrimaryKey]
    public ulong Id { get; set; }

    /// <summary>The distinguished name of the subject, e.g. <c>CN=example.com</c>.</summary>
    [Key(0)] public string Subject { get; set; } = "";

    /// <summary>The distinguished name of the issuer.</summary>
    [Key(1)] public string Issuer { get; set; } = "";

    /// <summary>The serial number, in uppercase hex, as crt.sh shows it.</summary>
    [Key(2)] public string SerialNumber { get; set; } = "";

    /// <summary>The start of the validity, in Unix milliseconds.</summary>
    [Key(3)] public long NotBefore { get; set; }

    /// <summary>The end of the validity, in Unix milliseconds.</summary>
    [Key(4)] public long NotAfter { get; set; }

    /// <summary>The DNS names of the subject alternative name extension, as written, wildcards included.</summary>
    [Key(5)] public string[] DnsNames { get; set; } = [];

    /// <summary>The IP addresses of the subject alternative name extension.</summary>
    [Key(6)] public string[] IpAddresses { get; set; } = [];

    /// <summary>Domain keys derived from the original names, also when indexing an existing archive.</summary>
    [IgnoreMember, NmdbxIndex]
    public string[] Domains
    {
        get
        {
            if (this.DnsNames.Length == 0)
            {
                return CertificateParser.CommonNameDomain(this.Subject) is { } name ? [NormalizeDomain(name)] : [];
            }

            // Most names are already lowercase. Let the generated index writer loop over the original array
            // without allocating an iterator or changing the spelling stored in the metadata.
            foreach (var dnsName in this.DnsNames)
            {
                if (dnsName.Length == 0 || !ReferenceEquals(NormalizeDomain(dnsName), dnsName))
                {
                    return this.DnsNames.Select(NormalizeDomain).Where(value => value.Length != 0).ToArray();
                }
            }

            return this.DnsNames;
        }
    }

    public static string NormalizeDomain(string domain) => domain.TrimEnd('.').ToLowerInvariant();
}
