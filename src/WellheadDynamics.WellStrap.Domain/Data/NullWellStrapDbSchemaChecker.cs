using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;

namespace WellheadDynamics.WellStrap.Data;

/// <summary>Used when no database provider supplies a checker.</summary>
public class NullWellStrapDbSchemaChecker : IWellStrapDbSchemaChecker, ITransientDependency
{
    public Task<SchemaState> CheckAsync() => Task.FromResult(new SchemaState(true, true, 0, 0));
}
