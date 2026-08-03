using System.IO.Enumeration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace rancher_devops_operator.Services;

public interface IClusterFilter
{
    /// <summary>Returns true when a project targeting <paramref name="clusterName"/> should be reconciled by this operator instance.</summary>
    bool Matches(string? clusterName);

    /// <summary>Configured raw include patterns (for logging / status). Empty when no include filter is set.</summary>
    IReadOnlyList<string> Patterns { get; }

    /// <summary>Configured raw exclude patterns (for logging / status). Empty when no exclude filter is set.</summary>
    IReadOnlyList<string> ExcludePatterns { get; }

    bool IsFilterEnabled { get; }
}

/// <summary>
/// Shards the operator across replicas by cluster name. Reads
/// <c>Rancher:ClusterNameFilter</c> (or flat <c>ClusterNameFilter</c>) and
/// <c>Rancher:ClusterNameExcludeFilter</c> (or flat <c>ClusterNameExcludeFilter</c>) —
/// each a comma or semicolon separated list of glob patterns (<c>*</c>, <c>?</c>),
/// matched case-insensitively against <c>spec.clusterName</c>. Exclude wins over include.
/// Examples:
///   Filter=*-nprd                — all non-prod clusters
///   Filter=*-prd,*-prod          — production clusters (either suffix)
///   Filter=srm-nprd              — a single specific cluster
///   ExcludeFilter=*-dr           — everything except DR clusters
/// Empty/unset value → match everything (backwards compatible).
/// </summary>
public class ClusterFilter : IClusterFilter
{
    private readonly string[] _patterns;
    private readonly string[] _excludePatterns;
    private readonly ILogger<ClusterFilter> _logger;

    public IReadOnlyList<string> Patterns => _patterns;
    public IReadOnlyList<string> ExcludePatterns => _excludePatterns;
    public bool IsFilterEnabled => _patterns.Length > 0 || _excludePatterns.Length > 0;

    public ClusterFilter(IConfiguration configuration, ILogger<ClusterFilter> logger)
    {
        _logger = logger;
        _patterns = ParsePatterns(configuration, "Rancher:ClusterNameFilter", "ClusterNameFilter");
        _excludePatterns = ParsePatterns(configuration, "Rancher:ClusterNameExcludeFilter", "ClusterNameExcludeFilter");
    }

    // Prefer the nested key, but fall back to the flat env var when the nested
    // value is missing OR blank (appsettings.json ships nested keys as "", so
    // IConfiguration.GetValue's default-on-missing-key behavior never kicks in here).
    private static string[] ParsePatterns(IConfiguration configuration, string nestedKey, string flatKey)
    {
        var nested = configuration[nestedKey];
        var raw = string.IsNullOrWhiteSpace(nested) ? configuration[flatKey] : nested;
        return string.IsNullOrWhiteSpace(raw)
            ? Array.Empty<string>()
            : raw.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    public bool Matches(string? clusterName)
    {
        if (_patterns.Length == 0 && _excludePatterns.Length == 0) return true; // no filter = pass everything
        if (string.IsNullOrEmpty(clusterName)) return false; // filter set but no name = drop

        foreach (var pattern in _excludePatterns)
        {
            if (FileSystemName.MatchesSimpleExpression(pattern, clusterName, ignoreCase: true))
            {
                return false;
            }
        }

        if (_patterns.Length == 0) return true; // exclude-only mode

        foreach (var pattern in _patterns)
        {
            if (FileSystemName.MatchesSimpleExpression(pattern, clusterName, ignoreCase: true))
            {
                return true;
            }
        }
        return false;
    }
}
