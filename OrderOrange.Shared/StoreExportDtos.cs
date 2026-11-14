namespace OrderOrange.Shared;

/// <summary>
/// One copy of a store's own data, in one file format (partner portal → Backup).
/// State: "queued", "running", "building" (the Access file is being assembled),
/// "ready" or "failed".
/// </summary>
public record StoreExportJobDto(
    string Format,
    string State,
    /// <summary>The table being copied right now.</summary>
    string? Table,
    /// <summary>Rows copied so far, all tables together.</summary>
    long Rows,
    /// <summary>Other stores' copies that run before this one.</summary>
    int Ahead,
    long SizeBytes,
    DateTime? ReadyAt,
    DateTime? ExpiresAt,
    /// <summary>The key of the download link, once ready.</summary>
    string? Key,
    /// <summary>"failed" or "space" — the portal words it in the reader's language.</summary>
    string? Error,
    /// <summary>Until then a ready file is handed back as it is instead of being rebuilt.</summary>
    DateTime? FreshUntil = null);

/// <summary>What the store can ask for ("xlsx", "mdb") and how its copies stand.</summary>
public record StoreExportStatusDto(List<string> Formats, List<StoreExportJobDto> Jobs);
