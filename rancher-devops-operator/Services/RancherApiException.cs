using System.Net;

namespace rancher_devops_operator.Services;

/// <summary>
/// Exception thrown by <see cref="RancherApiService"/> when a Rancher HTTP call fails.
/// Carries the operation name, the target resource, the HTTP status code and a snippet
/// of the response body so downstream code (and CRD status) can show something useful.
/// </summary>
public class RancherApiException : Exception
{
    public string Operation { get; }
    public string? Target { get; }
    public HttpStatusCode? HttpStatus { get; }
    public string? ResponseBody { get; }

    public RancherApiException(
        string operation,
        string? target,
        HttpStatusCode? httpStatus,
        string? responseBody,
        string message,
        Exception? inner = null)
        : base(message, inner)
    {
        Operation = operation;
        Target = target;
        HttpStatus = httpStatus;
        ResponseBody = responseBody;
    }

    public static string BuildMessage(string operation, string? target, HttpStatusCode? status, string? body)
    {
        var op = string.IsNullOrEmpty(target) ? operation : $"{operation} '{target}'";
        var statusPart = status.HasValue
            ? $"{(int)status.Value} ({status.Value})"
            : "no response";
        var snippet = string.IsNullOrWhiteSpace(body)
            ? string.Empty
            : $" — {Truncate(body.Trim(), 500)}";
        return $"{op} failed: {statusPart}{snippet}";
    }

    private static string Truncate(string value, int max)
        => value.Length <= max ? value : value.Substring(0, max) + "…";
}
