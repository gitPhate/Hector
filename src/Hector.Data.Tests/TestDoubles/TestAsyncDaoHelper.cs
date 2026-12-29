using Hector.Data.Entities;

namespace Hector.Data.Tests.TestDoubles;

internal class TestAsyncDaoHelper(bool ignoreEscape) : BaseAsyncDaoHelper(ignoreEscape)
{
    public override string ParameterPrefix => "@";
    public override string EscapeLeftStr => "[";
    public override string EscapeRightStr => "]";

    public override string StringConcatOperator => string.Empty;
    public override string SubstringFunction => string.Empty;
    public override string TrimStartFunction => string.Empty;
    public override string TrimEndFunction => string.Empty;
    public override string TrimFunction => string.Empty;
    public override string UpperFunction => string.Empty;
    public override string LowerFunction => string.Empty;
    public override string LengthFunction => string.Empty;
    public override string ReplaceFunction => string.Empty;
    public override string IsNullFunction => string.Empty;
    public override string SequenceValue => string.Empty;

    public override (int? Precision, int? Scale) GetNumericPrecision(EntityPropertyInfo entityPropertyInfo) => (null, null);
    public override string MapDbTypeToSqlType(EntityPropertyInfo propertyInfo) => string.Empty;
}
