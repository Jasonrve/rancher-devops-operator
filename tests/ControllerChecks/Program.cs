using k8s;
using k8s.Models;
using KubeOps.Operator;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using rancher_devops_operator.Controller;
using rancher_devops_operator.Entities;
using rancher_devops_operator.Services;

var services = new ServiceCollection();
var builder = services.AddKubernetesOperator();
var register = typeof(ProjectController).Assembly.GetType("OperatorBuilderExtensions")?
    .GetMethod("RegisterComponents") ?? throw new Exception("Component registration is missing.");
register.Invoke(null, [builder]);
if (!services.Any(service => service.ImplementationType == typeof(ProjectController)))
    throw new Exception("Project controller is not registered.");

var controller = new ProjectController(
    NullLogger<ProjectController>.Instance, null!, null!, new Events(),
    new ConfigurationBuilder().Build());
var entity = new V1Project
{
    Metadata = new V1ObjectMeta { Name = "test" },
    Spec = new V1Project.ProjectSpec { ManagementPolicies = ["Create"] }
};

var deleted = await controller.DeletedAsync(entity, CancellationToken.None);
if (!deleted.IsSuccess) throw new Exception("Skipped deletion should succeed.");

entity.Status = null!;
var reconciled = await controller.ReconcileAsync(entity, CancellationToken.None);
if (reconciled.IsSuccess || reconciled.ErrorMessage != "event failed")
    throw new Exception("Reconciliation errors must be reported.");

sealed class Events : IKubernetesEventService
{
    public Task CreateEventAsync<TEntity>(TEntity entity, string reason, string message,
        string type = "Normal", CancellationToken cancellationToken = default)
        where TEntity : IKubernetesObject<V1ObjectMeta>
        => reason == "ReconcileStarted" ? Task.FromException(new InvalidOperationException("event failed")) : Task.CompletedTask;
}
