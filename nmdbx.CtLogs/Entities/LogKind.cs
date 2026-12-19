namespace nmdbx.CtLogs.Entities;

/// <summary>The API a log serves its entries with.</summary>
public enum LogKind : byte
{
    /// <summary>RFC 6962: <c>ct/v1/get-sth</c> and <c>ct/v1/get-entries</c>.</summary>
    Rfc6962 = 0,

    /// <summary>The static CT API (C2SP static-ct-api): a checkpoint, data tiles and issuers by fingerprint.</summary>
    Tiled = 1,
}
