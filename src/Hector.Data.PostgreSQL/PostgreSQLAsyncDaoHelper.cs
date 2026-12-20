using Hector.Data.Entities;
using Hector.Data.Entities.Attributes;

namespace Hector.Data.PostgreSQL
{
    public class PostgreSQLAsyncDaoHelper(bool ignoreEscape) : BaseAsyncDaoHelper(ignoreEscape)
    {
        private const int _decimalNumericPrecision = 18;
        private const int _decimalNumericScale = 5;

        public override string ParameterPrefix => ":";

        public override string StringConcatOperator => "||";

        public override string EscapeLeftStr => "\"";

        public override string EscapeRightStr => EscapeLeftStr;

        public override string SubstringFunction => "substr({0}, {1}, {2})";

        public override string TrimStartFunction => "trim(leading ' ' from {0})";

        public override string TrimEndFunction => "trim(trailing ' ' from {0})";

        public override string TrimFunction => "trim(both ' ' from {0})";

        public override string UpperFunction => "upper({0})";

        public override string LowerFunction => "lower({0})";

        public override string LengthFunction => "length({0})";

        public override string ReplaceFunction => "replace({0}, {1}, {2})";

        public override string IsNullFunction => "coalesce({0}, {1})";

        public override string SequenceValue => "nextval('{0}')";

        public override (int? Precision, int? Scale) GetNumericPrecision(EntityPropertyInfo entityPropertyInfo) =>
            entityPropertyInfo.DbType switch
            {
                PropertyDbType.Decimal => (_decimalNumericPrecision, _decimalNumericScale),
                PropertyDbType.Numeric => (entityPropertyInfo.NumericPrecision, entityPropertyInfo.NumericScale),
                _ => (null, null)
            };

        public override string MapDbTypeToSqlType(EntityPropertyInfo propertyInfo)
        {
            (int? precision, int? scale) = GetNumericPrecision(propertyInfo);

            return
                propertyInfo.DbType switch
                {
                    PropertyDbType.Blob => "bytea",
                    PropertyDbType.Boolean => "boolean",
                    PropertyDbType.Byte => "smallint",
                    PropertyDbType.ByteArray => "bytea",
                    PropertyDbType.Clob => "text",
                    PropertyDbType.DateTime => "timestamp",
                    PropertyDbType.DateTime2 => "timestamp",
                    PropertyDbType.Decimal => $"numeric({precision}, {scale})",
                    PropertyDbType.Double => "double precision",
                    PropertyDbType.Float => "real",
                    PropertyDbType.Integer => "integer",
                    PropertyDbType.Long => "bigint",
                    PropertyDbType.None => string.Empty,
                    PropertyDbType.Short => "smallint",
                    PropertyDbType.String => propertyInfo.MaxLength > 0 ? $"varchar({propertyInfo.MaxLength})" : "varchar",
                    PropertyDbType.Numeric => $"numeric({precision ?? 0}, {scale ?? 0})",
                    _ => string.Empty
                };
        }
    }
}
