using System;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.PostgreSQL
{
    public sealed record PostgreSQLDatabaseOptions(string ContainerDatabaseName)
    {
        /// <summary>Gets a connection string; runs after the dump restore, or on the empty database.</summary>
        public Func<string, CancellationToken, Task>? PrepareDatabaseAsync { get; init; }

        /// <summary>A <c>pg_restore</c>-compatible dump.</summary>
        public string? DumpFilePath { get; init; }

        public string Schema { get; init; } = "public";
        public bool IgnoreEscape { get; init; }
        public PostgreSQLTestContainerOptions ContainerOptions { get; init; } = new(ContainerDatabaseName);
    }
}
