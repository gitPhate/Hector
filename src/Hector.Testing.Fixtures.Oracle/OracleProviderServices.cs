using Hector.Data;
using Hector.Data.Oracle;
using Microsoft.Extensions.DependencyInjection;
using System;

namespace Hector.Testing.Fixtures.Oracle;

internal static class OracleProviderServices
{
    public static void AddAsyncDao(IServiceCollection services, string connectionString, OracleDatabaseOptions options) =>
        services.AddOracleAsyncDao(new AsyncDaoOptions(connectionString, options.Schema, options.IgnoreEscape));

    public static OracleTestContainer NewContainer(OracleDatabaseOptions options) =>
        new(options.ContainerOptions with
        {
            DatabaseName = options.ContainerDatabaseName,
            Username = options.Schema,
            DumpFolder = options.ContainerOptions.DumpFolder ?? DumpFile.FolderOf(options.DumpFilePath)
        });

    public static string RequireDumpFilePath(OracleDatabaseOptions options) =>
        options.DumpFilePath
        ?? throw new InvalidOperationException($"{nameof(OracleDatabaseOptions.DumpFilePath)} is required to acquire a non-empty database.");
}
