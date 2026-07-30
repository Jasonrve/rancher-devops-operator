using System.Collections.Concurrent;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Prometheus;

namespace rancher_devops_operator.Services;

public interface IClusterHealthCache
{
    /// <summary>Mark a cluster unhealthy for the configured TTL.</summary>
    void MarkUnhealthy(string clusterName, string reason);

    /// <summary>Clear any unhealthy mark for a cluster.</summary>
    void MarkHealthy(string clusterName);

    /// <summary>
    /// Return true if the cluster is currently marked unhealthy. Emits the recorded reason
    /// and expiry so callers can build a clear status message.
    /// </summary>
    bool TryGetUnhealthy(string clusterName, out string reason, out DateTime unhealthyUntilUtc);
}

/// <summary>
/// Process-wide, thread-safe cache used to short-circuit reconciles for a downstream
/// cluster whose Rancher agent is known to be disconnected. When one CRD fails with a
/// transient/disconnect error, every other CRD targeting the same cluster fails fast
/// (no HTTP wait) until the TTL expires or the cluster explicitly reports healthy again.
///
/// ponytail: ConcurrentDictionary + monotonic UTC compare — no timer, no eviction thread.
/// Entries just become stale in place and get overwritten on next update.
/// </summary>
public class ClusterHealthCache : IClusterHealthCache
{
    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.OrdinalIgnoreCase);
    private readonly TimeSpan _ttl;
    private readonly ILogger<ClusterHealthCache> _logger;

    private static readonly Gauge UnhealthyGauge = Metrics.CreateGauge(
        "rancher_operator_clusters_unhealthy",
        "Number of downstream clusters currently marked unhealthy by the circuit breaker.");

    private record Entry(DateTime UnhealthyUntilUtc, string Reason);

    public ClusterHealthCache(IConfiguration configuration, ILogger<ClusterHealthCache> logger)
    {
        _logger = logger;
        var ttlSeconds = configuration.GetValue<int>("Rancher:ClusterUnhealthyTtlSeconds", 60);
        if (ttlSeconds < 5) ttlSeconds = 5;
        _ttl = TimeSpan.FromSeconds(ttlSeconds);
    }

    public void MarkUnhealthy(string clusterName, string reason)
    {
        if (string.IsNullOrEmpty(clusterName)) return;
        var until = DateTime.UtcNow.Add(_ttl);
        var wasNew = !_entries.ContainsKey(clusterName);
        _entries[clusterName] = new Entry(until, reason);
        if (wasNew)
        {
            _logger.LogWarning("Cluster '{Cluster}' marked UNHEALTHY until {Until:o} — {Reason}", clusterName, until, reason);
        }
        else
        {
            _logger.LogDebug("Cluster '{Cluster}' unhealthy mark refreshed until {Until:o} — {Reason}", clusterName, until, reason);
        }
        UpdateGauge();
    }

    public void MarkHealthy(string clusterName)
    {
        if (string.IsNullOrEmpty(clusterName)) return;
        if (_entries.TryRemove(clusterName, out _))
        {
            _logger.LogInformation("Cluster '{Cluster}' marked HEALTHY (unhealthy cache cleared)", clusterName);
            UpdateGauge();
        }
    }

    public bool TryGetUnhealthy(string clusterName, out string reason, out DateTime unhealthyUntilUtc)
    {
        reason = string.Empty;
        unhealthyUntilUtc = DateTime.MinValue;
        if (string.IsNullOrEmpty(clusterName)) return false;
        if (!_entries.TryGetValue(clusterName, out var entry)) return false;
        if (DateTime.UtcNow >= entry.UnhealthyUntilUtc)
        {
            _entries.TryRemove(clusterName, out _);
            UpdateGauge();
            return false;
        }
        reason = entry.Reason;
        unhealthyUntilUtc = entry.UnhealthyUntilUtc;
        return true;
    }

    private void UpdateGauge()
    {
        // Cheap: count only live entries.
        var now = DateTime.UtcNow;
        var alive = 0;
        foreach (var e in _entries.Values)
        {
            if (now < e.UnhealthyUntilUtc) alive++;
        }
        UnhealthyGauge.Set(alive);
    }
}
