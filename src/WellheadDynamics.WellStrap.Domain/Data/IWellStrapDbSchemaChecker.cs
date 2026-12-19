using System.Threading.Tasks;

namespace WellheadDynamics.WellStrap.Data;

/// <summary>
/// What was found on looking at one database.
/// <paramref name="Pending"/> counts schema changes this version has that the database lacks;
/// <paramref name="Unknown"/> counts ones the database has that this version does not know.
/// </summary>
public record SchemaState(bool Exists, bool HasTables, int Pending, int Unknown);

/// <summary>
/// Looks at the database the current tenant resolves to and changes nothing. It must not create
/// a database that is missing.
/// </summary>
public interface IWellStrapDbSchemaChecker
{
    Task<SchemaState> CheckAsync();
}
