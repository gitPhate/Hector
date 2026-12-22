using Hector.Data;
using Hector.Data.PostgreSQL;
using Microsoft.Extensions.DependencyInjection;
using System;

namespace Hector.Testing.Fixtures.PostgreSQL
{
    internal static class PostgreSQLProviderServices
    {
        public static void AddAsyncDao(IServiceCollection services, string connectionString, PostgreSQLDatabaseOptions options) =>
            services.AddPostgreSQLAsyncDao(new AsyncDaoOptions(connectionString, options.Schema, options.IgnoreEscape));

        public static PostgreSQLTestContainer NewContainer(PostgreSQLDatabaseOptions options) =>
            new(options.ContainerOptions with
            {
                DatabaseName = options.ContainerDatabaseName,
                DumpFolder = options.ContainerOptions.DumpFolder ?? DumpFile.FolderOf(options.DumpFilePath)
            });

        public static string RequireDumpFilePath(PostgreSQLDatabaseOptions options) =>
            options.DumpFilePath
            ?? throw new InvalidOperationException($"{nameof(PostgreSQLDatabaseOptions.DumpFilePath)} is required to acquire a non-empty database.");
    }
}
