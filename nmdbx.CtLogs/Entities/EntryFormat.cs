namespace nmdbx.CtLogs.Entities;

/// <summary>How the parts of an entry are stored.</summary>
public enum EntryFormat : byte
{
    /// <summary>An X.509 entry, whose certificate is referenced by <see cref="CtEntry.CertificateId"/>, or in its payload.</summary>
    X509 = 0,

    /// <summary>
    /// A precertificate entry, whose precertificate and TBSCertificate are referenced by <see cref="CtEntry.CertificateId"/>,
    /// or in its payload.
    /// </summary>
    Precert = 1,

    /// <summary>An entry which couldn't be parsed: the payload is the leaf and the extra data as served.</summary>
    Raw = 2,
}
