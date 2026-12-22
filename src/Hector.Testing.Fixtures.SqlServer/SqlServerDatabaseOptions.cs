using System;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Testing.Fixtures.SqlServer
{
    public sealed record SqlServerDatabaseOptions(string ContainerDatabaseName)
    {
        /// <summary>Gets a connection string; runs after the dump restore, or on the empty database.</summary>
        public Func<string, CancellationToken, Task>? PrepareDatabaseAsync { get; init; }

        /// <summary>A <c>.bak</c> backup.</summary>
        public string? DumpFilePath { get; init; }

        public string Schema { get; init; } = "dbo";
        public bool IgnoreEscape { get; init; }
        public SqlServerTestContainerOptions ContainerOptions { get; init; } = new(ContainerDatabaseName);
    }
}
