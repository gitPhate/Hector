using Hector.Data.Entities;
using Hector.Data.Entities.Attributes;
using System;

namespace Hector.Data.Oracle.Tests.IntegrationTests;

[EntityInfo(TableName = "UPPER_ITEMS")]
public class UpperItem : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "ID", DbType = PropertyDbType.Integer, IsPrimaryKey = true, ColumnOrder = 10)]
    public int Id { get; set; }

    [EntityPropertyInfo(ColumnName = "NAME", DbType = PropertyDbType.String, MaxLength = 50, IsNullable = true, ColumnOrder = 20)]
    public string? Name { get; set; }
}

[EntityInfo(TableName = "UPPER_NUMBERS")]
public class UpperNumberRow : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "ID", DbType = PropertyDbType.Integer, IsPrimaryKey = true, ColumnOrder = 10)]
    public int Id { get; set; }

    [EntityPropertyInfo(ColumnName = "BYTE_VALUE", DbType = PropertyDbType.Byte, IsNullable = true, ColumnOrder = 20)]
    public byte? ByteValue { get; set; }

    [EntityPropertyInfo(ColumnName = "SHORT_VALUE", DbType = PropertyDbType.Short, IsNullable = true, ColumnOrder = 30)]
    public short? ShortValue { get; set; }

    [EntityPropertyInfo(ColumnName = "INTEGER_VALUE", DbType = PropertyDbType.Integer, IsNullable = true, ColumnOrder = 40)]
    public int? IntegerValue { get; set; }

    [EntityPropertyInfo(ColumnName = "LONG_VALUE", DbType = PropertyDbType.Long, IsNullable = true, ColumnOrder = 50)]
    public long? LongValue { get; set; }

    [EntityPropertyInfo(ColumnName = "FLOAT_VALUE", DbType = PropertyDbType.Float, IsNullable = true, ColumnOrder = 60)]
    public float? FloatValue { get; set; }

    [EntityPropertyInfo(ColumnName = "DOUBLE_VALUE", DbType = PropertyDbType.Double, IsNullable = true, ColumnOrder = 70)]
    public double? DoubleValue { get; set; }

    [EntityPropertyInfo(ColumnName = "DECIMAL_VALUE", DbType = PropertyDbType.Decimal, IsNullable = true, ColumnOrder = 80)]
    public decimal? DecimalValue { get; set; }

    [EntityPropertyInfo(ColumnName = "NUMERIC_VALUE", DbType = PropertyDbType.Numeric, NumericPrecision = 12, NumericScale = 4, IsNullable = true, ColumnOrder = 90)]
    public decimal? NumericValue { get; set; }
}

[EntityInfo(TableName = "UPPER_TEXTS")]
public class UpperTextRow : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "ID", DbType = PropertyDbType.Integer, IsPrimaryKey = true, ColumnOrder = 10)]
    public int Id { get; set; }

    [EntityPropertyInfo(ColumnName = "STRING_VALUE", DbType = PropertyDbType.String, MaxLength = 100, IsNullable = true, ColumnOrder = 20)]
    public string? StringValue { get; set; }

    [EntityPropertyInfo(ColumnName = "CLOB_VALUE", DbType = PropertyDbType.Clob, IsNullable = true, ColumnOrder = 30)]
    public string? ClobValue { get; set; }
}

[EntityInfo(TableName = "UPPER_DATES")]
public class UpperDateRow : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "ID", DbType = PropertyDbType.Integer, IsPrimaryKey = true, ColumnOrder = 10)]
    public int Id { get; set; }

    [EntityPropertyInfo(ColumnName = "DATETIME_VALUE", DbType = PropertyDbType.DateTime, IsNullable = true, ColumnOrder = 20)]
    public DateTime? DateTimeValue { get; set; }
}

[EntityInfo(TableName = "UPPER_MOMENTS")]
public class UpperMomentRow : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "ID", DbType = PropertyDbType.Integer, IsPrimaryKey = true, ColumnOrder = 10)]
    public int Id { get; set; }

    [EntityPropertyInfo(ColumnName = "MOMENT", DbType = PropertyDbType.DateTime2, IsNullable = true, ColumnOrder = 20)]
    public DateTime? Moment { get; set; }
}

[EntityInfo(TableName = "UPPER_BOOLEANS")]
public class UpperBooleanRow : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "ID", DbType = PropertyDbType.Integer, IsPrimaryKey = true, ColumnOrder = 10)]
    public int Id { get; set; }

    [EntityPropertyInfo(ColumnName = "FLAG", DbType = PropertyDbType.Boolean, IsNullable = true, ColumnOrder = 20)]
    public bool? Flag { get; set; }
}

/// <summary>Declared out of <c>ColumnOrder</c>, with a renamed column and a property that is not a column.</summary>
[EntityInfo(TableName = "UPPER_SHAPED")]
public class UpperShapedRow : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "QUANTITY", DbType = PropertyDbType.Integer, ColumnOrder = 30)]
    public int Quantity { get; set; }

    public string? NotAColumn { get; set; }

    [EntityPropertyInfo(ColumnName = "CAPTION", DbType = PropertyDbType.String, MaxLength = 50, ColumnOrder = 20)]
    public string? Label { get; set; }

    [EntityPropertyInfo(ColumnName = "ID", DbType = PropertyDbType.Integer, IsPrimaryKey = true, ColumnOrder = 10)]
    public int Id { get; set; }
}

[EntityInfo(TableName = "UPPER ORDER DETAILS")]
public class UpperSpacedTableRow : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "ID", DbType = PropertyDbType.Integer, IsPrimaryKey = true, ColumnOrder = 10)]
    public int Id { get; set; }

    [EntityPropertyInfo(ColumnName = "NOTE", DbType = PropertyDbType.String, MaxLength = 50, IsNullable = true, ColumnOrder = 20)]
    public string? Note { get; set; }
}

/// <summary>Its table exists only in the custom schema.</summary>
[EntityInfo(TableName = "UPPER_SCHEMA_ROWS")]
public class UpperSchemaRow : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "ID", DbType = PropertyDbType.Integer, IsPrimaryKey = true, ColumnOrder = 10)]
    public int Id { get; set; }

    [EntityPropertyInfo(ColumnName = "NAME", DbType = PropertyDbType.String, MaxLength = 50, IsNullable = true, ColumnOrder = 20)]
    public string? Name { get; set; }
}
