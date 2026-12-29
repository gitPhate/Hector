using Hector.Data.Entities;
using Hector.Data.Entities.Attributes;
using System;
using System.Threading;

namespace Hector.Data.Tests.Shared;

[EntityInfo(TableName = "Items")]
public class Item : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "Id", DbType = PropertyDbType.Integer, IsPrimaryKey = true, ColumnOrder = 10)]
    public int Id { get; set; }

    [EntityPropertyInfo(ColumnName = "Name", DbType = PropertyDbType.String, MaxLength = 50, IsNullable = true, ColumnOrder = 20)]
    public string? Name { get; set; }
}

[EntityInfo(TableName = "NumberRows")]
public class NumberRow : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "Id", DbType = PropertyDbType.Integer, IsPrimaryKey = true, ColumnOrder = 10)]
    public int Id { get; set; }

    [EntityPropertyInfo(ColumnName = "ByteValue", DbType = PropertyDbType.Byte, IsNullable = true, ColumnOrder = 20)]
    public byte? ByteValue { get; set; }

    [EntityPropertyInfo(ColumnName = "ShortValue", DbType = PropertyDbType.Short, IsNullable = true, ColumnOrder = 30)]
    public short? ShortValue { get; set; }

    [EntityPropertyInfo(ColumnName = "IntegerValue", DbType = PropertyDbType.Integer, IsNullable = true, ColumnOrder = 40)]
    public int? IntegerValue { get; set; }

    [EntityPropertyInfo(ColumnName = "LongValue", DbType = PropertyDbType.Long, IsNullable = true, ColumnOrder = 50)]
    public long? LongValue { get; set; }

    [EntityPropertyInfo(ColumnName = "FloatValue", DbType = PropertyDbType.Float, IsNullable = true, ColumnOrder = 60)]
    public float? FloatValue { get; set; }

    [EntityPropertyInfo(ColumnName = "DoubleValue", DbType = PropertyDbType.Double, IsNullable = true, ColumnOrder = 70)]
    public double? DoubleValue { get; set; }

    [EntityPropertyInfo(ColumnName = "DecimalValue", DbType = PropertyDbType.Decimal, IsNullable = true, ColumnOrder = 80)]
    public decimal? DecimalValue { get; set; }

    [EntityPropertyInfo(ColumnName = "NumericValue", DbType = PropertyDbType.Numeric, NumericPrecision = 12, NumericScale = 4, IsNullable = true, ColumnOrder = 90)]
    public decimal? NumericValue { get; set; }
}

[EntityInfo(TableName = "TextRows")]
public class TextRow : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "Id", DbType = PropertyDbType.Integer, IsPrimaryKey = true, ColumnOrder = 10)]
    public int Id { get; set; }

    [EntityPropertyInfo(ColumnName = "StringValue", DbType = PropertyDbType.String, MaxLength = 100, IsNullable = true, ColumnOrder = 20)]
    public string? StringValue { get; set; }

    [EntityPropertyInfo(ColumnName = "ClobValue", DbType = PropertyDbType.Clob, IsNullable = true, ColumnOrder = 30)]
    public string? ClobValue { get; set; }
}

[EntityInfo(TableName = "DateRows")]
public class DateRow : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "Id", DbType = PropertyDbType.Integer, IsPrimaryKey = true, ColumnOrder = 10)]
    public int Id { get; set; }

    [EntityPropertyInfo(ColumnName = "DateTimeValue", DbType = PropertyDbType.DateTime, IsNullable = true, ColumnOrder = 20)]
    public DateTime? DateTimeValue { get; set; }

    [EntityPropertyInfo(ColumnName = "DateTime2Value", DbType = PropertyDbType.DateTime2, IsNullable = true, ColumnOrder = 30)]
    public DateTime? DateTime2Value { get; set; }
}

[EntityInfo(TableName = "BinaryRows")]
public class BinaryRow : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "Id", DbType = PropertyDbType.Integer, IsPrimaryKey = true, ColumnOrder = 10)]
    public int Id { get; set; }

    [EntityPropertyInfo(ColumnName = "ByteArrayValue", DbType = PropertyDbType.ByteArray, IsNullable = true, ColumnOrder = 20)]
    public byte[]? ByteArrayValue { get; set; }

    [EntityPropertyInfo(ColumnName = "BlobValue", DbType = PropertyDbType.Blob, IsNullable = true, ColumnOrder = 30)]
    public byte[]? BlobValue { get; set; }
}

[EntityInfo(TableName = "BooleanRows")]
public class BooleanRow : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "Id", DbType = PropertyDbType.Integer, IsPrimaryKey = true, ColumnOrder = 10)]
    public int Id { get; set; }

    [EntityPropertyInfo(ColumnName = "Flag", DbType = PropertyDbType.Boolean, IsNullable = true, ColumnOrder = 20)]
    public bool? Flag { get; set; }
}

[EntityInfo(TableName = "NoKeyRows")]
public class NoKeyRow : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "Code", DbType = PropertyDbType.String, MaxLength = 10, IsNullable = true, ColumnOrder = 10)]
    public string? Code { get; set; }
}

[EntityInfo(TableName = "KeyOnlyRows")]
public class KeyOnlyRow : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "Id", DbType = PropertyDbType.Integer, IsPrimaryKey = true, ColumnOrder = 10)]
    public int Id { get; set; }

    [EntityPropertyInfo(ColumnName = "Kind", DbType = PropertyDbType.Integer, IsPrimaryKey = true, ColumnOrder = 20)]
    public int Kind { get; set; }
}

/// <summary>Declared out of <c>ColumnOrder</c>, with a renamed column and a property that is not a column.</summary>
[EntityInfo(TableName = "ShapedRows")]
public class ShapedRow : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "Quantity", DbType = PropertyDbType.Integer, ColumnOrder = 30)]
    public int Quantity { get; set; }

    public string? NotAColumn { get; set; }

    [EntityPropertyInfo(ColumnName = "Caption", DbType = PropertyDbType.String, MaxLength = 50, ColumnOrder = 20)]
    public string? Label { get; set; }

    [EntityPropertyInfo(ColumnName = "Id", DbType = PropertyDbType.Integer, IsPrimaryKey = true, ColumnOrder = 10)]
    public int Id { get; set; }
}

/// <summary>Only the table name needs escaping.</summary>
[EntityInfo(TableName = "Order Details")]
public class SpacedTableRow : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "Id", DbType = PropertyDbType.Integer, IsPrimaryKey = true, ColumnOrder = 10)]
    public int Id { get; set; }

    [EntityPropertyInfo(ColumnName = "Note", DbType = PropertyDbType.String, MaxLength = 50, IsNullable = true, ColumnOrder = 20)]
    public string? Note { get; set; }
}

/// <summary>Only the column names need escaping.</summary>
[EntityInfo(TableName = "ReservedRows")]
public class ReservedColumnRow : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "Order", DbType = PropertyDbType.Integer, IsPrimaryKey = true, ColumnOrder = 10)]
    public int Order { get; set; }

    [EntityPropertyInfo(ColumnName = "Unit Price", DbType = PropertyDbType.Integer, ColumnOrder = 20)]
    public int UnitPrice { get; set; }
}

/// <summary>Its table exists only in <see cref="DataDatabaseFixture.CustomSchema"/>.</summary>
[EntityInfo(TableName = "SchemaRows")]
public class SchemaRow : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "Id", DbType = PropertyDbType.Integer, IsPrimaryKey = true, ColumnOrder = 10)]
    public int Id { get; set; }

    [EntityPropertyInfo(ColumnName = "Name", DbType = PropertyDbType.String, MaxLength = 50, IsNullable = true, ColumnOrder = 20)]
    public string? Name { get; set; }
}

/// <summary>No nullable value types: for the tests that are not about <c>NULL</c>.</summary>
[EntityInfo(TableName = "PreciseRows")]
public class PreciseRow : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "Id", DbType = PropertyDbType.Integer, IsPrimaryKey = true, ColumnOrder = 10)]
    public int Id { get; set; }

    [EntityPropertyInfo(ColumnName = "Moment", DbType = PropertyDbType.DateTime2, ColumnOrder = 20)]
    public DateTime Moment { get; set; }

    [EntityPropertyInfo(ColumnName = "DecimalValue", DbType = PropertyDbType.Decimal, ColumnOrder = 30)]
    public decimal DecimalValue { get; set; }

    [EntityPropertyInfo(ColumnName = "NumericValue", DbType = PropertyDbType.Numeric, NumericPrecision = 12, NumericScale = 4, ColumnOrder = 40)]
    public decimal NumericValue { get; set; }
}

/// <summary>Cancels <see cref="CancelOnRead"/> while a row is being mapped.</summary>
public class CancellingRow : IBaseEntity
{
    public static readonly AsyncLocal<CancellationTokenSource?> CancelOnRead = new();

    private int _id;

    [EntityPropertyInfo(ColumnName = "Id", DbType = PropertyDbType.Integer, ColumnOrder = 10)]
    public int Id
    {
        get => _id;
        set
        {
            _id = value;
            CancelOnRead.Value?.Cancel();
        }
    }
}
