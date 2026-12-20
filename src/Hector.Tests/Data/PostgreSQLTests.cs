using FluentAssertions;
using Hector.Data;
using Hector.Data.Entities;
using Hector.Data.Entities.Attributes;
using Hector.Data.PostgreSQL;
using Hector.Data.Queries;
using Npgsql;
using NpgsqlTypes;

namespace Hector.Tests.Data
{
    [EntityInfo(Alias = "a", TableName = "ALL_KEYS")]
    public class AllKeysItem : IBaseEntity
    {
        [EntityPropertyInfo(ColumnName = "ID", DbType = PropertyDbType.Long, IsPrimaryKey = true, ColumnOrder = 10)]
        public long Id { get; set; }

        [EntityPropertyInfo(ColumnName = "KIND", DbType = PropertyDbType.Integer, IsPrimaryKey = true, ColumnOrder = 20)]
        public int Kind { get; set; }
    }

    [EntityInfo(Alias = "n", TableName = "NO_KEY")]
    public class NoKeyItem : IBaseEntity
    {
        [EntityPropertyInfo(ColumnName = "CODE", DbType = PropertyDbType.String, MaxLength = 5, ColumnOrder = 10)]
        public string? Code { get; set; }
    }

    [EntityInfo(Alias = "t", TableName = "TYPES")]
    public class TypesItem : IBaseEntity
    {
        [EntityPropertyInfo(ColumnName = "ID", DbType = PropertyDbType.Long, IsPrimaryKey = true, ColumnOrder = 10)]
        public long Id { get; set; }

        [EntityPropertyInfo(ColumnName = "FLAGS", DbType = PropertyDbType.Byte, IsNullable = true, ColumnOrder = 20)]
        public byte? Flags { get; set; }

        [EntityPropertyInfo(ColumnName = "PAYLOAD", DbType = PropertyDbType.ByteArray, IsNullable = true, ColumnOrder = 30)]
        public byte[]? Payload { get; set; }
    }

    public class PostgreSQLTests
    {
        private static PostgreSQLAsyncDao NewAsyncDao(bool ignoreEscape = false)
        {
            AsyncDaoOptions options = new("Host=localhost;Database=test", "public", ignoreEscape);
            return new PostgreSQLAsyncDao(options, new PostgreSQLAsyncDaoHelper(ignoreEscape), new PostgreSQLDbConnectionFactory(options.ConnectionString));
        }

        private static EntityPropertyInfo NewPropertyInfo(PropertyDbType dbType, int maxLength = -1, int precision = 0, int scale = 0) =>
            new(null!, dbType, typeof(object), "P", "C", 0, false, false, maxLength, precision, scale);

        [Fact]
        public void TestPostgreSQLAsyncDaoFactory()
        {
            IAsyncDao dao = AsyncDaoFactory.CreateAsyncDao(PostgreSQLAsyncDao.ProviderName, new("Host=localhost", "public", false));
            dao.Should().BeOfType<PostgreSQLAsyncDao>();
            dao.DaoHelper.Should().BeOfType<PostgreSQLAsyncDaoHelper>();
        }

        [Theory]
        [InlineData(false, "\"CODE\"")]
        [InlineData(true, "CODE")]
        public void TestEscapeValue(bool ignoreEscape, string expected)
        {
            IAsyncDaoHelper helper = new PostgreSQLAsyncDaoHelper(ignoreEscape);
            helper.EscapeValue("CODE").Should().Be(expected);
        }

        [Fact]
        public void TestHelperSyntax()
        {
            IAsyncDaoHelper helper = new PostgreSQLAsyncDaoHelper(false);
            helper.ParameterPrefix.Should().Be(":");
            helper.BuildParameterName(3).Should().Be(":P3");
            helper.StringConcatOperator.Should().Be("||");
            helper.IsNullFunction.Should().Be("coalesce({0}, {1})");
            helper.SequenceValue.Should().Be("nextval('{0}')");
            helper.TrimStartFunction.Should().Be("trim(leading ' ' from {0})");
            helper.TrimEndFunction.Should().Be("trim(trailing ' ' from {0})");
            helper.TrimFunction.Should().Be("trim(both ' ' from {0})");
        }

        [Theory]
        [InlineData(PropertyDbType.Blob, "bytea")]
        [InlineData(PropertyDbType.Boolean, "boolean")]
        [InlineData(PropertyDbType.Byte, "smallint")]
        [InlineData(PropertyDbType.ByteArray, "bytea")]
        [InlineData(PropertyDbType.Clob, "text")]
        [InlineData(PropertyDbType.DateTime, "timestamp")]
        [InlineData(PropertyDbType.DateTime2, "timestamp")]
        [InlineData(PropertyDbType.Decimal, "numeric(18, 5)")]
        [InlineData(PropertyDbType.Double, "double precision")]
        [InlineData(PropertyDbType.Float, "real")]
        [InlineData(PropertyDbType.Integer, "integer")]
        [InlineData(PropertyDbType.Long, "bigint")]
        [InlineData(PropertyDbType.None, "")]
        [InlineData(PropertyDbType.Short, "smallint")]
        public void TestMapDbTypeToSqlType(PropertyDbType dbType, string expected)
        {
            IAsyncDaoHelper helper = new PostgreSQLAsyncDaoHelper(false);
            helper.MapDbTypeToSqlType(NewPropertyInfo(dbType)).Should().Be(expected);
        }

        [Fact]
        public void TestMapDbTypeToSqlTypeWithLengthAndPrecision()
        {
            IAsyncDaoHelper helper = new PostgreSQLAsyncDaoHelper(false);
            helper.MapDbTypeToSqlType(NewPropertyInfo(PropertyDbType.String, maxLength: 50)).Should().Be("varchar(50)");
            helper.MapDbTypeToSqlType(NewPropertyInfo(PropertyDbType.String)).Should().Be("varchar");
            helper.MapDbTypeToSqlType(NewPropertyInfo(PropertyDbType.Numeric, precision: 12, scale: 3)).Should().Be("numeric(12, 3)");
        }

        [Fact]
        public void TestGetNumericPrecision()
        {
            IAsyncDaoHelper helper = new PostgreSQLAsyncDaoHelper(false);
            helper.GetNumericPrecision(NewPropertyInfo(PropertyDbType.Decimal)).Should().Be((18, 5));
            helper.GetNumericPrecision(NewPropertyInfo(PropertyDbType.Numeric, precision: 12, scale: 3)).Should().Be((12, 3));
            helper.GetNumericPrecision(NewPropertyInfo(PropertyDbType.Integer)).Should().Be((null, null));
        }

        [Fact]
        public void TestBulkCopyQueryWithEscape()
        {
            PostgreSQLAsyncDao dao = NewAsyncDao(false);
            EntityDefinition<BulkItem> definition = new();
            EntityPropertyInfo[] columns = PostgreSQLInsertBuilder.GetOrderedColumns(definition);

            string query = PostgreSQLInsertBuilder.BuildInsertText(dao.DaoHelper, dao.Schema, definition.TableName, columns);

            query.Should().Be("INSERT INTO public.\"BULK\" (\"ID\", \"CODE\") SELECT \"ID\", \"CODE\" FROM UNNEST(:P0, :P1) AS S(\"ID\", \"CODE\")");
        }

        [Fact]
        public void TestBulkCopyQueryIgnoringEscape()
        {
            PostgreSQLAsyncDao dao = NewAsyncDao(true);
            EntityDefinition<BulkItem> definition = new();
            EntityPropertyInfo[] columns = PostgreSQLInsertBuilder.GetOrderedColumns(definition);

            string query = PostgreSQLInsertBuilder.BuildInsertText(dao.DaoHelper, dao.Schema, definition.TableName, columns);

            query.Should().Be("INSERT INTO public.BULK (ID, CODE) SELECT ID, CODE FROM UNNEST(:P0, :P1) AS S(ID, CODE)");
        }

        [Theory]
        [InlineData(false, "ON CONFLICT (\"ID\") DO UPDATE SET \"CODE\" = EXCLUDED.\"CODE\"")]
        [InlineData(true, "ON CONFLICT (ID) DO UPDATE SET CODE = EXCLUDED.CODE")]
        public void TestUpsertQuery(bool ignoreEscape, string expectedConflictClause)
        {
            PostgreSQLAsyncDao dao = NewAsyncDao(ignoreEscape);
            EntityDefinition<BulkItem> definition = new();
            EntityPropertyInfo[] columns = PostgreSQLInsertBuilder.GetOrderedColumns(definition);

            string query = PostgreSQLInsertBuilder.BuildUpsertText(dao.DaoHelper, dao.Schema, definition.TableName, columns, definition.PrimaryKeyFields);

            query.Should().EndWith(expectedConflictClause);
            query.Should().StartWith("INSERT INTO public.");
        }

        [Fact]
        public void TestUpsertQueryWhenAllColumnsArePrimaryKey()
        {
            PostgreSQLAsyncDao dao = NewAsyncDao(false);
            EntityDefinition<AllKeysItem> definition = new();
            EntityPropertyInfo[] columns = PostgreSQLInsertBuilder.GetOrderedColumns(definition);

            string query = PostgreSQLInsertBuilder.BuildUpsertText(dao.DaoHelper, dao.Schema, definition.TableName, columns, definition.PrimaryKeyFields);

            query.Should().EndWith("ON CONFLICT (\"ID\", \"KIND\") DO NOTHING");
        }

        [Fact]
        public async Task TestUpsertWithoutPrimaryKeyThrows()
        {
            PostgreSQLAsyncDao dao = NewAsyncDao(false);

            Func<Task> action = () => dao.ExecuteUpsertAsync([new NoKeyItem { Code = "A" }]);

            await action.Should().ThrowAsync<NotSupportedException>();
        }

        [Fact]
        public void TestParametersAreTypedArrays()
        {
            EntityDefinition<TypesItem> definition = new();
            EntityPropertyInfo[] columns = PostgreSQLInsertBuilder.GetOrderedColumns(definition);
            TypesItem[] items =
            [
                new TypesItem { Id = 1, Flags = 7, Payload = [1, 2] },
                new TypesItem { Id = 2, Flags = null, Payload = null }
            ];

            SqlParameter[] parameters = PostgreSQLInsertBuilder.BuildParameters(definition, columns, items);

            parameters.Should().HaveCount(3);
            NpgsqlParameter[] rawParameters = parameters.Select(x => (NpgsqlParameter)x.RawParameter!).ToArray();

            rawParameters.Select(x => x.ParameterName).Should().Equal("P0", "P1", "P2");
            rawParameters[0].NpgsqlDbType.Should().Be(NpgsqlDbType.Array | NpgsqlDbType.Bigint);
            rawParameters[0].Value.Should().BeEquivalentTo(new long[] { 1, 2 });
            rawParameters[1].NpgsqlDbType.Should().Be(NpgsqlDbType.Array | NpgsqlDbType.Smallint);
            rawParameters[1].Value.Should().BeEquivalentTo(new short?[] { 7, null });
            rawParameters[2].NpgsqlDbType.Should().Be(NpgsqlDbType.Array | NpgsqlDbType.Bytea);
            ((byte[]?[])rawParameters[2].Value!)[0].Should().Equal(1, 2);
            ((byte[]?[])rawParameters[2].Value!)[1].Should().BeNull();
        }
    }
}
