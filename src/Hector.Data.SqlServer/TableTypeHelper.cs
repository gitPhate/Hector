using Hector.Data.Entities;
using Hector.Data.Entities.Attributes;
using Hector.Data.Queries;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Hector.Data.SqlServer;

public class TableTypeHelper(IAsyncDao asyncDao)
{
    private readonly IAsyncDao _dao = asyncDao;

    public string CreateTableTypeSqlDefinition<T>(string? tableName = null) where T : IBaseEntity =>
        CreateTableTypeSqlDefinition(new EntityDefinition<T>(), tableName);

    public string CreateTableTypeSqlDefinition<T>(EntityDefinition<T> entityDefinition, string? tableName = null)
        where T : IBaseEntity =>
        CreateTableTypeSqlDefinition((EntityDefinition)entityDefinition, tableName);

    public string CreateTableTypeSqlDefinition(EntityDefinition entityDefinition, string? tableName = null) =>
        BuildTableTypeSqlDefinition(_dao, entityDefinition, tableName);

    private static string BuildTableTypeSqlDefinition(IAsyncDao dao, EntityDefinition entityDefinition, string? tableName = null)
    {
        tableName ??= entityDefinition.TableName;
        string tableTypeName = $"{dao.Schema}{dao.DaoHelper.EscapeValue($"T_{tableName}")}";

        StringBuilder builder = new($"create type {tableTypeName} as table ({Environment.NewLine}");

        // A table-valued parameter is bound by position: the columns must follow the order of the upsert
        EntityPropertyInfo[] propertyInfoList =
            entityDefinition
                .PropertyInfoList
                .OrderBy(x => x.ColumnOrder)
                .ToArray();

        for (int i = 0; i < propertyInfoList.Length; ++i)
        {
            EntityPropertyInfo propertyInfo = propertyInfoList[i];

            string sqlType = dao.DaoHelper.MapDbTypeToSqlType(propertyInfo);
            string sqlName = dao.DaoHelper.EscapeValue(propertyInfo.ColumnName);
            string sqlNullable = propertyInfo.IsNullable ? "null" : "not null";

            builder.Append($"{sqlName} {sqlType} {sqlNullable}");
            if (i != propertyInfoList.Length - 1)
            {
                builder.Append($",{Environment.NewLine}");
            }
        }

        builder.Append($"{Environment.NewLine})");

        return builder.ToString();
    }

    /// <summary>Creates the table types of the entities, dropping and creating again the ones that changed.</summary>
    public async Task CreateTableTypesForEntitiesAsync(IEnumerable<Type> entityTypes, int timeoutInSeconds = 30, CancellationToken cancellationToken = default)
    {
        EntityDefinition[] entityDefinitions =
            entityTypes
                .Select(x => new EntityDefinition(x))
                .ToArray();

        if (entityDefinitions.Length == 0)
        {
            return;
        }

        // A changed type is dropped and created again: a failure must not leave it missing
        await _dao
            .ExecuteInTransactionAsync
            (
                x => CreateOrRecreateTableTypesAsync(x, entityDefinitions, timeoutInSeconds, cancellationToken),
                cancellationToken: cancellationToken
            )
            .ConfigureAwait(false);
    }

    public async Task CreateTableTypesForEntitiesAsync(Assembly assembly, Func<Type, EntityInfoAttribute, bool>? predicate = null, int timeoutInSeconds = 30, CancellationToken cancellationToken = default)
    {
        var assemblies =
            assembly
                .GetReferencedAssemblies()
                .Select(Assembly.Load)
                .Union([assembly])
                .Distinct();

        var entityTypes =
            EntityHelper
                .GetAllEntityTypesInAssemblyList(assemblies, predicate);

        await CreateTableTypesForEntitiesAsync(entityTypes, timeoutInSeconds, cancellationToken).ConfigureAwait(false);
    }

    private static async Task CreateOrRecreateTableTypesAsync(IAsyncDao dao, EntityDefinition[] entityDefinitions, int timeoutInSeconds, CancellationToken cancellationToken)
    {
        ILookup<string, string> existingColumns =
            (await GetExistingTableTypesDetailsAsync(dao).ConfigureAwait(false))
                .OrderBy(x => x.ColumnId)
                .ToLookup(x => x.TableTypeName, GetColumnDeclaration, StringComparer.OrdinalIgnoreCase);

        StringBuilder commandBuilder = new();

        foreach (EntityDefinition entityDefinition in entityDefinitions)
        {
            string tableTypeName = $"T_{entityDefinition.TableName}";

            if (existingColumns.Contains(tableTypeName))
            {
                if (existingColumns[tableTypeName].SequenceEqual(GetColumnDeclarations(dao.DaoHelper, entityDefinition), StringComparer.OrdinalIgnoreCase))
                {
                    continue;
                }

                commandBuilder.AppendLine($"drop type {dao.Schema}{dao.DaoHelper.EscapeValue(tableTypeName)};");
            }

            commandBuilder.Append(BuildTableTypeSqlDefinition(dao, entityDefinition));
            commandBuilder.AppendLine(";");
        }

        if (commandBuilder.Length == 0)
        {
            return;
        }

        await dao
            .ExecuteNonQueryAsync(commandBuilder.ToString(), null, timeoutInSeconds, cancellationToken)
            .ConfigureAwait(false);
    }

    private static async Task<TableTypeDetailDbItem[]> GetExistingTableTypesDetailsAsync(IAsyncDao dao)
    {
        const string query = @"
select t.name as TableTypeName,
c.name as ColumnName,
st.name as ColumnType,
c.max_length as MaxLength,
c.is_nullable as IsNullable,
cast(c.column_id as int) as ColumnId,
cast(c.[precision] as int) as NumericPrecision,
cast(c.scale as int) as NumericScale
from sys.table_types t
inner join sys.columns c on t.type_table_object_id = c.object_id
inner join sys.types st on c.system_type_id = st.system_type_id 
and c.user_type_id = st.user_type_id 
where t.is_table_type = 1";

        // The dao schema ends with the dot; without one, the types are created in the default schema of the user
        string schema = dao.Schema.TrimEnd('.');
        string schemaParameterName = dao.DaoHelper.BuildParameterName("Schema");

        IQueryBuilder builder =
            dao
                .NewQueryBuilder(query);

        if (schema.Length == 0)
        {
            builder.SetQuery($"{query} and t.schema_id = SCHEMA_ID()");
        }
        else
        {
            builder
                .SetQuery($"{query} and t.schema_id = SCHEMA_ID(PARSENAME({schemaParameterName}, 1))")
                .AddParam(schemaParameterName, schema);
        }

        TableTypeDetailDbItem[] tableTypes =
            await dao
                .ExecuteSelectQueryAsync<TableTypeDetailDbItem>(builder)
                .ConfigureAwait(false);

        return tableTypes;
    }

    // The declarations of the columns, in order, as written by the definition of the type
    private static IEnumerable<string> GetColumnDeclarations(IAsyncDaoHelper daoHelper, EntityDefinition entityDefinition) =>
        entityDefinition
            .PropertyInfoList
            .OrderBy(x => x.ColumnOrder)
            .Select(x => GetColumnDeclaration(x.ColumnName.Trim('[', ']'), daoHelper.MapDbTypeToSqlType(x), x.IsNullable));

    private static string GetColumnDeclaration(TableTypeDetailDbItem column)
    {
        string sqlType =
            column.ColumnType switch
            {
                // max_length is in bytes, two for each nvarchar character, and -1 stands for max
                "nvarchar" or "varbinary" when column.MaxLength == -1 => $"{column.ColumnType}(max)",
                "nvarchar" => $"{column.ColumnType}({column.MaxLength / 2})",
                "varbinary" => $"{column.ColumnType}({column.MaxLength})",
                "decimal" or "numeric" => $"{column.ColumnType}({column.NumericPrecision}, {column.NumericScale})",
                _ => column.ColumnType
            };

        return GetColumnDeclaration(column.ColumnName, sqlType, column.IsNullable);
    }

    private static string GetColumnDeclaration(string name, string sqlType, bool isNullable) =>
        $"{name} {sqlType} {(isNullable ? "null" : "not null")}";
}

#nullable disable

[EntityInfo(TableName = "TableTypeDetailDbItem", IsView = true)]
class TableTypeDetailDbItem : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "TableTypeName", DbType = PropertyDbType.String, IsNullable = false, MaxLength = 128, ColumnOrder = 10)]
    public string TableTypeName { get; set; }

    [EntityPropertyInfo(ColumnName = "ColumnName", DbType = PropertyDbType.String, IsNullable = true, MaxLength = 128, ColumnOrder = 20)]
    public string ColumnName { get; set; }

    [EntityPropertyInfo(ColumnName = "ColumnType", DbType = PropertyDbType.String, IsNullable = false, MaxLength = 128, ColumnOrder = 30)]
    public string ColumnType { get; set; }

    [EntityPropertyInfo(ColumnName = "MaxLength", DbType = PropertyDbType.Integer, IsNullable = false, ColumnOrder = 40)]
    public int MaxLength { get; set; }

    [EntityPropertyInfo(ColumnName = "IsNullable", DbType = PropertyDbType.Boolean, IsNullable = true, ColumnOrder = 50)]
    public bool IsNullable { get; set; }

    [EntityPropertyInfo(ColumnName = "ColumnId", DbType = PropertyDbType.Integer, IsNullable = false, ColumnOrder = 60)]
    public int ColumnId { get; set; }

    [EntityPropertyInfo(ColumnName = "NumericPrecision", DbType = PropertyDbType.Integer, IsNullable = false, ColumnOrder = 70)]
    public int NumericPrecision { get; set; }

    [EntityPropertyInfo(ColumnName = "NumericScale", DbType = PropertyDbType.Integer, IsNullable = false, ColumnOrder = 80)]
    public int NumericScale { get; set; }
}
