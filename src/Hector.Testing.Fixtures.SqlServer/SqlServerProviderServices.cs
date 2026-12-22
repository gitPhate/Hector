using Hector.Data;
using Hector.Data.SqlServer;
using Microsoft.Extensions.DependencyInjection;
using System;

namespace Hector.Testing.Fixtures.SqlServer
{
    internal static class SqlServerProviderServices
    {
        public static void AddAsyncDao(IServiceCollection services, string connectionString, SqlServerDatabaseOptions options) =>
            services.AddSqlServerAsyncDao(new AsyncDaoOptions(connectionString, options.Schema, options.IgnoreEscape));

        public static SqlServerTestContainer NewContainer(SqlServerDatabaseOptions options) =>
            new(options.ContainerOptions with
            {
                DatabaseName = options.ContainerDatabaseName,
                DumpFolder = options.ContainerOptions.DumpFolder ?? DumpFile.FolderOf(options.DumpFilePath)
            });

        public static string RequireDumpFilePath(SqlServerDatabaseOptions options) =>
            options.DumpFilePath
            ?? throw new InvalidOperationException($"{nameof(SqlServerDatabaseOptions.DumpFilePath)} is required to acquire a non-empty database.");
    }
}
