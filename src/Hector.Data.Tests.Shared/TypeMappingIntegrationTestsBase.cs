using FluentAssertions;
using Hector.Data.Entities;
using Hector.Data.Entities.Attributes;
using System;
using System.Data.Common;
using System.Threading.Tasks;

namespace Hector.Data.Tests.Shared;

public abstract class TypeMappingIntegrationTestsBase(DataDatabaseFixture fixture) : DatabaseTestsBase(fixture)
{
    private async Task CreateTableAsync(PropertyDbType dbType, int maxLength)
    {
        bool isNumeric = dbType == PropertyDbType.Numeric;
        EntityPropertyInfo column = new(null!, dbType, typeof(object), "Value", "Value", 0, true, false, maxLength, isNumeric ? 10 : 0, isNumeric ? 2 : 0);
        string table = $"\"TypeMapping_{dbType}\"";

        await ExecuteSqlAsync($"DROP TABLE IF EXISTS {table}");
        await ExecuteSqlAsync($"CREATE TABLE {table} (\"Value\" {Dao.DaoHelper.MapDbTypeToSqlType(column)})");
    }

    [Theory]
    [InlineData(PropertyDbType.Byte)]
    [InlineData(PropertyDbType.ByteArray)]
    [InlineData(PropertyDbType.Short)]
    [InlineData(PropertyDbType.Integer)]
    [InlineData(PropertyDbType.Long)]
    [InlineData(PropertyDbType.String)]
    [InlineData(PropertyDbType.Float)]
    [InlineData(PropertyDbType.Double)]
    [InlineData(PropertyDbType.Decimal)]
    [InlineData(PropertyDbType.DateTime)]
    [InlineData(PropertyDbType.DateTime2)]
    [InlineData(PropertyDbType.Boolean)]
    [InlineData(PropertyDbType.Blob)]
    [InlineData(PropertyDbType.Clob)]
    [InlineData(PropertyDbType.Numeric)]
    public async Task MapDbTypeToSqlType_AnyDbType_IsAcceptedByTheDatabase(PropertyDbType dbType)
    {
        Func<Task> act = () => CreateTableAsync(dbType, dbType == PropertyDbType.String ? 50 : -1);

        await act.Should().NotThrowAsync<DbException>();
    }

    [Fact]
    public virtual async Task MapDbTypeToSqlType_StringWithoutMaxLength_IsAcceptedByTheDatabase()
    {
        Func<Task> act = () => CreateTableAsync(PropertyDbType.String, -1);

        await act.Should().NotThrowAsync<DbException>();
    }
}
