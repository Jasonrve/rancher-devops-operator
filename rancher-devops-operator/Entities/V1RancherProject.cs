using k8s.Models;
using KubeOps.Abstractions.Entities;

namespace rancher_devops_operator.Entities;

// Renamed from V1RancherProject to V1Project; Kind changed to Project.
[KubernetesEntity(Group = "rancher.devops.io", ApiVersion = "v1", Kind = "Project")]
public class V1Project : CustomKubernetesEntity<V1Project.ProjectSpec, V1Project.ProjectStatus>
{
    public class ProjectSpec
    {
        /// <summary>
        /// Name of the Rancher cluster (not cluster ID)
        /// </summary>
        public string ClusterName { get; set; } = string.Empty;

        /// <summary>
        /// Display name for the Rancher project
        /// </summary>
        public string DisplayName { get; set; } = string.Empty;

        /// <summary>
        /// Description of the project
        /// </summary>
        public string? Description { get; set; }

        /// <summary>
        /// List of namespaces to create and associate with this project
        /// </summary>
        public List<string> Namespaces { get; set; } = new();

        /// <summary>
        /// Project members with their roles
        /// </summary>
        public List<ProjectMember> Members { get; set; } = new();

        /// <summary>
        /// Resource quotas for the project (optional)
        /// </summary>
        public ResourceQuota? ResourceQuota { get; set; }

        /// <summary>
        /// Management policies controlling allowed actions: "Create", "Delete", "Observe".
        /// If omitted or empty, defaults to ["Create"] (Delete/Observe are opt-in).
        /// - Create: Allows creating projects/namespaces/members
        /// - Delete: Allows deleting projects and removing namespace associations
        /// - Observe: Discovers and adds existing namespaces/members from project to CRD spec
        /// </summary>
        public List<string> ManagementPolicies { get; set; } = new(){ "Create" };

        /// <summary>
        /// Namespace-specific management policies controlling namespace actions: "Create", "Update", "Delete".
        /// If omitted or empty, defaults to ["Create", "Update"] (Delete is opt-in).
        /// - Create: Allows creating namespaces
        /// - Update: Allows (re)assigning namespaces into or out of the Rancher project (disassociation/move)
        /// - Delete: Allows deleting namespaces ONLY when controller CleanupNamespaces=true (otherwise acts like Update)
        /// </summary>
        public List<string> NamespaceManagementPolicies { get; set; } = new() { "Create", "Update" };
    }

    public class ProjectMember
    {
        /// <summary>
        /// Principal ID (user or group)
        /// </summary>
        public string PrincipalId { get; set; } = string.Empty;

        /// <summary>
        /// Optional principal name to resolve to an ID if PrincipalId not provided
        /// </summary>
        public string? PrincipalName { get; set; }

        /// <summary>
        /// Role to assign (e.g., "project-owner", "project-member")
        /// </summary>
        public string Role { get; set; } = string.Empty;
    }

    public class ResourceQuota
    {
        public string? LimitsCpu { get; set; }
        public string? LimitsMemory { get; set; }
        public string? RequestsCpu { get; set; }
        public string? RequestsMemory { get; set; }
    }

    public class ProjectStatus
    {
        /// <summary>
        /// Rancher project ID (c-xxxxx:p-xxxxx)
        /// </summary>
        public string? ProjectId { get; set; }

        /// <summary>
        /// Rancher cluster ID
        /// </summary>
        public string? ClusterId { get; set; }

        /// <summary>
        /// Current phase of the resource
        /// </summary>
        public string Phase { get; set; } = "Pending";

        /// <summary>
        /// List of namespaces created by the operator (not merely assigned or moved)
        /// </summary>
        public List<string> CreatedNamespaces { get; set; } = new();

        /// <summary>
        /// List of namespaces that were manually removed (cluster/Rancher UI) and should NOT be recreated even if present in spec
        /// </summary>
        public List<string> ManuallyRemovedNamespaces { get; set; } = new();

        /// <summary>
        /// Last reconciliation time
        /// </summary>
        public DateTime? LastReconcileTime { get; set; }

        /// <summary>
        /// Timestamp when the controller first successfully created or took over the project
        /// </summary>
        public DateTime? CreatedTimestamp { get; set; }

        /// <summary>
        /// Timestamp of last successful status update (end of reconcile)
        /// </summary>
        public DateTime? LastUpdatedTimestamp { get; set; }

        /// <summary>
        /// Error message if any. Kept for backwards compatibility; mirrors LastError.Message.
        /// </summary>
        public string? ErrorMessage { get; set; }

        /// <summary>
        /// Structured details of the most recent failure. Cleared on successful reconcile.
        /// </summary>
        public LastErrorInfo? LastError { get; set; }

        /// <summary>
        /// Number of consecutive failed reconciles for this resource. Resets to 0 on success.
        /// </summary>
        public int RetryCount { get; set; } = 0;

        /// <summary>
        /// Time of the most recent failed reconcile attempt. Cleared on success.
        /// </summary>
        public DateTime? LastRetryTime { get; set; }

        /// <summary>
        /// List of configured members
        /// </summary>
        public List<string> ConfiguredMembers { get; set; } = new();

        /// <summary>
        /// Name of the operator instance/shard (Rancher:InstanceName, defaults to pod hostname)
        /// that last reconciled this resource. Useful when running multiple sharded replicas
        /// to confirm which one owns/touched a given Project.
        /// </summary>
        public string? ManagedByInstance { get; set; }
    }

    public class LastErrorInfo
    {
        /// <summary>Human-friendly error message.</summary>
        public string Message { get; set; } = string.Empty;

        /// <summary>Error category: Transient, Auth, NotFound, Config, Unknown.</summary>
        public string Category { get; set; } = "Unknown";

        /// <summary>Operator operation that failed (e.g. CreateNamespace, GetProject).</summary>
        public string Operation { get; set; } = string.Empty;

        /// <summary>When the error was observed.</summary>
        public DateTime Timestamp { get; set; }

        /// <summary>HTTP status code if the underlying failure was an HTTP response.</summary>
        public int? HttpStatus { get; set; }
    }
}
