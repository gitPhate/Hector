using System;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.Oracle;

/// <param name="ContainerDatabaseName">The pluggable database created with the container.</param>
public sealed record OracleDatabaseOptions(string ContainerDatabaseName)
{
    /// <summary>Gets a connection string; runs after the dump restore, or on the empty database.</summary>
    public Func<string, CancellationToken, Task>? PrepareDatabaseAsync { get; init; }

    /// <summary>A Data Pump <c>.dmp</c> export.</summary>
    public string? DumpFilePath { get; init; }

    /// <summary>The schema inside the dump, remapped to <see cref="Schema"/>; null when they are the same.</summary>
    public string? DumpSchema { get; init; }

    /// <summary>The user that owns the tables and that the leases connect as.</summary>
    public string Schema { get; init; } = "APP";

    public bool IgnoreEscape { get; init; }
    public OracleTestContainerOptions ContainerOptions { get; init; } = new(ContainerDatabaseName);
}
