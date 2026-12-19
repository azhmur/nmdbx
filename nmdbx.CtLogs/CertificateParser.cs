using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using nmdbx.CtLogs.Entities;

namespace nmdbx.CtLogs;

/// <summary>Reads the <see cref="CertificateMetadata"/> of a certificate or a precertificate.</summary>
public static class CertificateParser
{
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
