using System.Linq;
using FluentAssertions;
using Hector.Data;
using Hector.Data.Entities;
using Hector.Data.Entities.Attributes;
using Hector.Data.PostgreSQL;
using Hector.Data.Queries;
using Npgsql;
using NpgsqlTypes;

namespace Hector.Data.PostgreSQL.Tests
{
    public class PostgreSQLInsertBuilderTests
    {
        private static PostgreSQLAsyncDao NewAsyncDao(bool ignoreEscape = false)
        {
            AsyncDaoOptions options = new("Host=localhost;Database=test", "public", ignoreEscape);
            return new PostgreSQLAsyncDao(options, new PostgreSQLAsyncDaoHelper(ignoreEscape), new PostgreSQLDbConnectionFactory(options.ConnectionString));
        }

        [Fact]
        public void BuildInsertText_EscapeEnabled_ReturnsQuotedUnnestInsert()
        {
            PostgreSQLAsyncDao dao = NewAsyncDao(false);
            EntityDefinition<BulkItem> definition = new();
            EntityPropertyInfo[] columns = PostgreSQLInsertBuilder.GetOrderedColumns(definition);

            string query = PostgreSQLInsertBuilder.BuildInsertText(dao.DaoHelper, dao.Schema, definition.TableName, columns);

            query.Should().Be("INSERT INTO public.\"BULK\" (\"ID\", \"CODE\") SELECT \"ID\", \"CODE\" FROM UNNEST(:P0, :P1) AS S(\"ID\", \"CODE\")");
        }

        [Fact]
        public void BuildInsertText_IgnoreEscape_ReturnsUnquotedUnnestInsert()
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
        public void BuildUpsertText_IgnoreEscapeFlag_ReturnsOnConflictClause(bool ignoreEscape, string expectedConflictClause)
        {
            PostgreSQLAsyncDao dao = NewAsyncDao(ignoreEscape);
            EntityDefinition<BulkItem> definition = new();
            EntityPropertyInfo[] columns = PostgreSQLInsertBuilder.GetOrderedColumns(definition);

            string query = PostgreSQLInsertBuilder.BuildUpsertText(dao.DaoHelper, dao.Schema, definition.TableName, columns, definition.PrimaryKeyFields);

            query.Should().EndWith(expectedConflictClause);
            query.Should().StartWith("INSERT INTO public.");
        }

        [Fact]
        public void BuildUpsertText_AllColumnsArePrimaryKey_ReturnsDoNothingConflictClause()
        {
            PostgreSQLAsyncDao dao = NewAsyncDao(false);
            EntityDefinition<AllKeysItem> definition = new();
            EntityPropertyInfo[] columns = PostgreSQLInsertBuilder.GetOrderedColumns(definition);

            string query = PostgreSQLInsertBuilder.BuildUpsertText(dao.DaoHelper, dao.Schema, definition.TableName, columns, definition.PrimaryKeyFields);

            query.Should().EndWith("ON CONFLICT (\"ID\", \"KIND\") DO NOTHING");
        }

        [Fact]
        public void BuildParameters_TypedColumns_ReturnsTypedArrayParameters()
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
