namespace CartonStash.Core.Models;

/// <summary>
/// How the installed version compares with the source's available version, as WinGet's comparer decides (002 R7.1).
/// </summary>
public enum VersionStatus
{
    Unknown,
    Same,
    Older,
    Newer,
}

/// <summary>
/// A package as the UI sees it. Plain data, decoupled from the WinGet COM types
/// so view models and tests never touch COM objects directly.
/// </summary>
/// <param name="UpdateAvailable">WinGet's own verdict (<c>CatalogPackage.IsUpdateAvailable</c>);
/// we never compare version strings ourselves.</param>
/// <param name="Source">The source the package is matched to; empty when WinGet doesn't manage it (002 R3.1).</param>
public sealed record PackageInfo(
    string Id,
    string Name,
    string? InstalledVersion,
    string? AvailableVersion,
    string Source,
    bool UpdateAvailable = false)
{
    /// <summary>The installed program's own entry ID (<c>ARP\...</c>, <c>MSIX\...</c>); null for search results (002 R6).</summary>
    public string? InstalledId { get; init; }

    /// <summary>
    /// False when the row was linked to <see cref="Id"/> through the source manifest rather than by WinGet itself; such
    /// rows never claim WinGet's update verdict (002 R6.4).
    /// </summary>
    public bool IsPrimaryMatch { get; init; } = true;

    /// <summary>Installed vs available, decided by WinGet (002 R7.1). Unknown for unmanaged or uncomparable versions.</summary>
    public VersionStatus VersionStatus { get; init; }

    /// <summary>
    /// How it's installed (014 R3.8, Q7): <see cref="InstallScope.User"/> or <see cref="InstallScope.System"/>; null when
    /// unknown or not read. Only <c>ReadInstalledAsync</c> sets it.
    /// </summary>
    public InstallScope? InstalledScope { get; init; }

    /// <summary>Identity of the row: several installed programs can share one WinGet ID (002 R6.5).</summary>
    public string Key => InstalledId ?? Id;

    /// <summary>
    /// "Name version", unless the name already carries the version, as installed entries often do ("Miniconda3
    /// py312_24.11.1-0 (Python 3.12.8 64-bit)"; 020 T11).
    /// </summary>
    public string NameWith(string? version) => NameWith(Name, version);

    /// <inheritdoc cref="NameWith(string?)"/>
    public static string NameWith(string name, string? version) =>
        string.IsNullOrWhiteSpace(version) || name.Contains(version, StringComparison.OrdinalIgnoreCase) ? name : $"{name} {version}";

    /// <summary>
    /// 003 R4.2 (BR-07): the same package for the queue and the rows. Two installed programs compare by installed entry
    /// ID (002 R6.5). When either side has none (a Search row), the WinGet ID and the source decide, so an update queued
    /// from Updates is seen from Search, and the same ID from two sources stays two packages.
    /// </summary>
    public bool IsSamePackage(PackageInfo other) =>
        InstalledId is not null && other.InstalledId is not null
            ? string.Equals(InstalledId, other.InstalledId, StringComparison.OrdinalIgnoreCase)
            : string.Equals(Id, other.Id, StringComparison.OrdinalIgnoreCase)
              && (string.IsNullOrEmpty(Source) || string.IsNullOrEmpty(other.Source) || string.Equals(Source, other.Source, StringComparison.OrdinalIgnoreCase));

    public bool IsInstalled => InstalledVersion is not null;

    public bool HasUpdate => IsInstalled && UpdateAvailable;

    /// <summary>WinGet can install, upgrade or uninstall it (002 R3.1).</summary>
    public bool IsManaged => Source.Length > 0;

    /// <summary>Text for the source column: the source name, or "Not managed by WinGet" (002 R3.1).</summary>
    public string SourceText => IsManaged ? Source : "Not managed by WinGet";
}
