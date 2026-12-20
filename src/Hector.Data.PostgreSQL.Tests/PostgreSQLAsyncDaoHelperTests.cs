using FluentAssertions;
using Hector.Data;
using Hector.Data.Entities;
using Hector.Data.Entities.Attributes;
using Hector.Data.PostgreSQL;

namespace Hector.Data.PostgreSQL.Tests
{
    public class PostgreSQLAsyncDaoHelperTests
    {
        private static EntityPropertyInfo NewPropertyInfo(PropertyDbType dbType, int maxLength = -1, int precision = 0, int scale = 0) =>
            new(null!, dbType, typeof(object), "P", "C", 0, false, false, maxLength, precision, scale);

        [Theory]
        [InlineData(false, "\"CODE\"")]
        [InlineData(true, "CODE")]
        public void EscapeValue_IgnoreEscapeFlag_ReturnsExpectedIdentifier(bool ignoreEscape, string expected)
        {
            IAsyncDaoHelper helper = new PostgreSQLAsyncDaoHelper(ignoreEscape);
            helper.EscapeValue("CODE").Should().Be(expected);
        }

        [Fact]
        public void Syntax_DefaultHelper_ReturnsPostgreSQLFragments()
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
        public void MapDbTypeToSqlType_EachDbType_ReturnsPostgreSQLType(PropertyDbType dbType, string expected)
        {
            IAsyncDaoHelper helper = new PostgreSQLAsyncDaoHelper(false);
            helper.MapDbTypeToSqlType(NewPropertyInfo(dbType)).Should().Be(expected);
        }

        [Fact]
        public void MapDbTypeToSqlType_LengthAndPrecision_ReturnsSizedType()
        {
            IAsyncDaoHelper helper = new PostgreSQLAsyncDaoHelper(false);
            helper.MapDbTypeToSqlType(NewPropertyInfo(PropertyDbType.String, maxLength: 50)).Should().Be("varchar(50)");
            helper.MapDbTypeToSqlType(NewPropertyInfo(PropertyDbType.String)).Should().Be("varchar");
            helper.MapDbTypeToSqlType(NewPropertyInfo(PropertyDbType.Numeric, precision: 12, scale: 3)).Should().Be("numeric(12, 3)");
        }

        [Fact]
        public void GetNumericPrecision_DecimalNumericAndInteger_ReturnsPrecisionOrNull()
        {
            IAsyncDaoHelper helper = new PostgreSQLAsyncDaoHelper(false);
            helper.GetNumericPrecision(NewPropertyInfo(PropertyDbType.Decimal)).Should().Be((18, 5));
            helper.GetNumericPrecision(NewPropertyInfo(PropertyDbType.Numeric, precision: 12, scale: 3)).Should().Be((12, 3));
            helper.GetNumericPrecision(NewPropertyInfo(PropertyDbType.Integer)).Should().Be((null, null));
        }
    }
}
