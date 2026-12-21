using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using nmdbx.CtLogs.Entities;

namespace nmdbx.CtLogs;

/// <summary>Reads the <see cref="CertificateMetadata"/> of a certificate or a precertificate.</summary>
public static class CertificateParser
{
    /// <summary>A DNS name in the subject of a certificate without DNS alternative names.</summary>
    internal static string? CommonNameDomain(string subject)
    {
        if (subject.Length == 0)
        {
            return null;
        }

        // Avoid rebuilding an X.500 name in the writer for a plain leading DNS common name.
        // Quoted and escaped values fail the host check and go through the full parser below.
        if (subject.StartsWith("CN=", StringComparison.OrdinalIgnoreCase))
        {
            var comma = subject.IndexOf(',');
            var candidate = comma < 0 ? subject[3..] : subject[3..comma];
            if (IsDomain(candidate))
            {
                return candidate;
            }
        }

        try
        {
            // Parse the distinguished name so a quoted comma or a CN inside another value isn't a separator.
            foreach (var rdn in new X500DistinguishedName(subject).EnumerateRelativeDistinguishedNames())
            {
                if (!rdn.HasMultipleElements && rdn.GetSingleElementType().Value == "2.5.4.3"
                    && rdn.GetSingleElementValue() is { } name)
                {
                    return IsDomain(name) ? name : null;
                }
            }
        }
        catch (Exception e) when (e is CryptographicException or ArgumentException)
        {
            // A subject which doesn't round-trip through the platform's X.500 parser is still stored.
        }

        return null;

        static bool IsDomain(string name)
            => Uri.CheckHostName(name.StartsWith("*.", StringComparison.Ordinal) ? name[2..] : name) == UriHostNameType.Dns;
    }

    /// <summary>
    /// What a DER certificate or precertificate says; null if it can't be parsed, which doesn't keep it from being
    /// stored.
    /// </summary>
    public static CertificateMetadata? Parse(ReadOnlySpan<byte> der)
    {
        try
        {
            using var certificate = X509CertificateLoader.LoadCertificate(der);
            var names = certificate.Extensions.OfType<X509SubjectAlternativeNameExtension>().FirstOrDefault();
            return new CertificateMetadata
            {
                Subject = certificate.Subject,
                Issuer = certificate.Issuer,
                SerialNumber = certificate.SerialNumber,

                // Local times, which the offset turns back into the instants.
                NotBefore = new DateTimeOffset(certificate.NotBefore).ToUnixTimeMilliseconds(),
                NotAfter = new DateTimeOffset(certificate.NotAfter).ToUnixTimeMilliseconds(),
                DnsNames = names?.EnumerateDnsNames().ToArray() ?? [],
                IpAddresses = names?.EnumerateIPAddresses().Select(address => address.ToString()).ToArray() ?? [],
            };
        }
        catch (Exception e) when (e is CryptographicException or FormatException or ArgumentException or OverflowException)
        {
            // Logs accept malformed certificates, whose entries are stored all the same.
            return null;
        }
    }
}
