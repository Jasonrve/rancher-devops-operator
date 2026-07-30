using System.Net;
using System.Net.Sockets;

namespace rancher_devops_operator.Services;

/// <summary>
/// Classifies exceptions raised while talking to Rancher / Kubernetes so we can
/// pick the right CRD phase, a human-friendly error message and the log level.
/// ponytail: single static function, string matching. If the taxonomy grows,
/// promote to a table-driven approach.
/// </summary>
public static class RancherErrorClassifier
{
    public enum Category
    {
        Transient,
        Auth,
        NotFound,
        Config,
        Unknown,
    }

    public record Classification(Category Category, string Phase, string FriendlyMessage, int? HttpStatus);

    // Known transient markers from Rancher / downstream cluster / network layer.
    private static readonly string[] TransientMarkers =
    {
        "cluster agent disconnected",
        "cannot connect to the cluster's kubernetes api",
        "cannot connect to the cluster",
        "connection refused",
        "i/o timeout",
        "no route to host",
        "connection reset",
        "broken pipe",
        "unexpected eof",
        "temporarily unavailable",
    };

    public static Classification Classify(Exception ex, string? clusterName = null)
    {
        var rex = FindRancherException(ex);
        var status = rex?.HttpStatus;
        var body = rex?.ResponseBody ?? string.Empty;
        var msg = ex.Message ?? string.Empty;

        // Timeout / socket / DNS failures — always transient.
        if (HasInner<TaskCanceledException>(ex) || HasInner<TimeoutException>(ex) ||
            HasInner<SocketException>(ex))
        {
            return new Classification(
                Category.Transient,
                "Disconnected",
                clusterName is null
                    ? $"Network/timeout talking to Rancher: {Short(msg)}"
                    : $"Downstream cluster '{clusterName}' unreachable (timeout/network): {Short(msg)}. Retrying.",
                (int?)status);
        }

        // Body/message markers for downstream disconnect from Rancher itself.
        if (ContainsAny(body, TransientMarkers) || ContainsAny(msg, TransientMarkers))
        {
            return new Classification(
                Category.Transient,
                "Disconnected",
                clusterName is null
                    ? $"Rancher reports downstream cluster unavailable: {Short(FirstNonEmpty(body, msg))}"
                    : $"Downstream cluster '{clusterName}' unavailable — Rancher agent disconnected: {Short(FirstNonEmpty(body, msg))}. Retrying.",
                (int?)status);
        }

        // HTTP status-based classification.
        if (status.HasValue)
        {
            var code = (int)status.Value;
            if (code == 502 || code == 503 || code == 504)
            {
                return new Classification(
                    Category.Transient,
                    "Disconnected",
                    clusterName is null
                        ? $"Rancher API returned {code} ({status.Value}). Retrying."
                        : $"Rancher API returned {code} ({status.Value}) for cluster '{clusterName}'. Rancher or downstream cluster may be temporarily unavailable. Retrying.",
                    code);
            }
            if (code == 401 || code == 403)
            {
                return new Classification(
                    Category.Auth,
                    "Error",
                    $"Rancher authentication failed ({code} {status.Value}). Check operator credentials / token.",
                    code);
            }
            if (code == 404)
            {
                return new Classification(
                    Category.NotFound,
                    "Error",
                    $"Resource not found in Rancher: {Short(BuildContext(rex, msg))}",
                    code);
            }
            if (code >= 400 && code < 500)
            {
                return new Classification(
                    Category.Config,
                    "Error",
                    $"Rancher rejected request ({code} {status.Value}): {Short(BuildContext(rex, msg))}",
                    code);
            }
            if (code == 500)
            {
                // 500 with no transient marker — treat as transient by default so we retry,
                // but say so clearly.
                return new Classification(
                    Category.Transient,
                    "Disconnected",
                    clusterName is null
                        ? $"Rancher API returned 500 (Internal Server Error): {Short(FirstNonEmpty(body, msg))}. Retrying."
                        : $"Rancher API returned 500 for cluster '{clusterName}': {Short(FirstNonEmpty(body, msg))}. Retrying.",
                    code);
            }
        }

        if (ex is InvalidOperationException)
        {
            return new Classification(Category.Config, "Error", Short(msg), (int?)status);
        }

        return new Classification(Category.Unknown, "Error", Short(msg), (int?)status);
    }

    private static RancherApiException? FindRancherException(Exception ex)
    {
        for (var cur = ex; cur != null; cur = cur.InnerException)
        {
            if (cur is RancherApiException rex) return rex;
        }
        return null;
    }

    private static bool HasInner<T>(Exception ex) where T : Exception
    {
        for (var cur = ex; cur != null; cur = cur.InnerException)
        {
            if (cur is T) return true;
        }
        return false;
    }

    private static bool ContainsAny(string haystack, string[] needles)
    {
        if (string.IsNullOrEmpty(haystack)) return false;
        foreach (var n in needles)
        {
            if (haystack.Contains(n, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private static string BuildContext(RancherApiException? rex, string fallback)
    {
        if (rex == null) return fallback;
        var body = rex.ResponseBody;
        if (!string.IsNullOrWhiteSpace(body)) return body;
        return rex.Message;
    }

    private static string FirstNonEmpty(params string?[] values)
    {
        foreach (var v in values)
        {
            if (!string.IsNullOrWhiteSpace(v)) return v;
        }
        return string.Empty;
    }

    private static string Short(string s, int max = 400)
    {
        if (string.IsNullOrEmpty(s)) return string.Empty;
        s = s.Replace('\n', ' ').Replace('\r', ' ').Trim();
        return s.Length <= max ? s : s.Substring(0, max) + "…";
    }
}
