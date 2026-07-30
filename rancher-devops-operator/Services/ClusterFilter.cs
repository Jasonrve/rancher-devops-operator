using System.IO.Enumeration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace rancher_devops_operator.Services;

public interface IClusterFilter
{
    /// <summary>Returns true when a project targeting <paramref name="clusterName"/> should be reconciled by this operator instance.</summary>
    bool Matches(string? clusterName);

    /// <summary>Configured raw patterns (for logging / status). Empty when no filter is set.</summary>
    IReadOnlyList<string> Patterns { get; }

    bool IsFilterEnabled { get; }
}

/// <summary>
/// Shards the operator across replicas by cluster name. Reads
/// <c>Rancher:ClusterNameFilter</c> (or flat <c>ClusterNameFilter</c>) — a comma
/// or semicolon separated list of glob patterns (<c>*</c>, <c>?</c>), matched
/// case-insensitively against <c>spec.clusterName</c>.
/// Examples:
///   <c>*-nprd</c>       — all non-prod clusters
///   <c>*-prd,*-prod</c> — production clusters (either suffix)
///   <c>srm-nprd</c>     — a single specific cluster
/// Empty/unset value → match everything (backwards compatible).
/// </summary>
public class ClusterFilter : IClusterFilter
{
    private readonly string[] _patterns;
    private readonly ILogger<ClusterFilter> _logger;

    public IReadOnlyList<string> Patterns => _patterns;
    public bool IsFilterEnabled => _patterns.Length > 0;

    public ClusterFilter(IConfiguration configuration, ILogger<ClusterFilter> logger)
    {
        _logger = logger;
        // Prefer the nested key, but fall back to the flat env var when the nested
        // value is missing OR blank (appsettings.json ships "Rancher:ClusterNameFilter": "",
        // so IConfiguration.GetValue's default-on-missing-key behavior never kicks in here).
        var nested = configuration["Rancher:ClusterNameFilter"];
        var raw = string.IsNullOrWhiteSpace(nested) ? configuration["ClusterNameFilter"] : nested;
        _patterns = string.IsNullOrWhiteSpace(raw)
            ? Array.Empty<string>()
            : raw.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    public bool Matches(string? clusterName)
    {
        if (_patterns.Length == 0) return true;           // no filter = pass everything
        if (string.IsNullOrEmpty(clusterName)) return false; // filter set but no name = drop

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
