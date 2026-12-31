using Hector.Data.Entities;
using Hector.Data.Entities.Attributes;
using System;

namespace Hector.Data.SqlServer.Tests;

[EntityInfo(TableName = "Plain")]
public class PlainRow : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "Id", DbType = PropertyDbType.Integer, IsPrimaryKey = true, ColumnOrder = 10)]
    public int Id { get; set; }

    [EntityPropertyInfo(ColumnName = "Name", DbType = PropertyDbType.String, MaxLength = 20, IsNullable = true, ColumnOrder = 20)]
    public string? Name { get; set; }
}

[EntityInfo(TableName = "Unordered")]
public class UnorderedRow : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "Name", DbType = PropertyDbType.String, MaxLength = 20, IsNullable = true, ColumnOrder = 20)]
    public string? Name { get; set; }

    [EntityPropertyInfo(ColumnName = "Id", DbType = PropertyDbType.Integer, IsPrimaryKey = true, ColumnOrder = 10)]
    public int Id { get; set; }
}

[EntityInfo(TableName = "Unbounded")]
public class UnboundedRow : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "Text", DbType = PropertyDbType.String, IsNullable = true, ColumnOrder = 10)]
    public string? Text { get; set; }
}

[EntityInfo(TableName = "Binary")]
public class BinaryColumnRow : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "Payload", DbType = PropertyDbType.ByteArray, IsNullable = true, ColumnOrder = 10)]
    public byte[]? Payload { get; set; }
}

[EntityInfo(TableName = "Bytes")]
public class ByteColumnRow : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "Flags", DbType = PropertyDbType.Byte, ColumnOrder = 10)]
    public byte Flags { get; set; }
}

[EntityInfo(TableName = "Numerics")]
public class NumericColumnRow : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "Amount", DbType = PropertyDbType.Numeric, NumericPrecision = 10, NumericScale = 2, ColumnOrder = 10)]
    public decimal Amount { get; set; }
}

[EntityInfo(TableName = "AllTypes")]
public class AllTypesRow : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "ByteValue", DbType = PropertyDbType.Byte, ColumnOrder = 10)]
    public byte ByteValue { get; set; }

    [EntityPropertyInfo(ColumnName = "ByteArrayValue", DbType = PropertyDbType.ByteArray, IsNullable = true, ColumnOrder = 20)]
    public byte[]? ByteArrayValue { get; set; }

    [EntityPropertyInfo(ColumnName = "ShortValue", DbType = PropertyDbType.Short, ColumnOrder = 30)]
    public short ShortValue { get; set; }

    [EntityPropertyInfo(ColumnName = "IntegerValue", DbType = PropertyDbType.Integer, ColumnOrder = 40)]
    public int IntegerValue { get; set; }

    [EntityPropertyInfo(ColumnName = "LongValue", DbType = PropertyDbType.Long, ColumnOrder = 50)]
    public long LongValue { get; set; }

    [EntityPropertyInfo(ColumnName = "StringValue", DbType = PropertyDbType.String, MaxLength = 30, IsNullable = true, ColumnOrder = 60)]
    public string? StringValue { get; set; }

    [EntityPropertyInfo(ColumnName = "FloatValue", DbType = PropertyDbType.Float, ColumnOrder = 70)]
    public float FloatValue { get; set; }

    [EntityPropertyInfo(ColumnName = "DoubleValue", DbType = PropertyDbType.Double, ColumnOrder = 80)]
    public double DoubleValue { get; set; }

    [EntityPropertyInfo(ColumnName = "DecimalValue", DbType = PropertyDbType.Decimal, ColumnOrder = 90)]
    public decimal DecimalValue { get; set; }

    [EntityPropertyInfo(ColumnName = "DateTimeValue", DbType = PropertyDbType.DateTime, ColumnOrder = 100)]
    public DateTime DateTimeValue { get; set; }

    [EntityPropertyInfo(ColumnName = "DateTime2Value", DbType = PropertyDbType.DateTime2, ColumnOrder = 110)]
    public DateTime DateTime2Value { get; set; }

    [EntityPropertyInfo(ColumnName = "BooleanValue", DbType = PropertyDbType.Boolean, ColumnOrder = 120)]
    public bool BooleanValue { get; set; }

    [EntityPropertyInfo(ColumnName = "BlobValue", DbType = PropertyDbType.Blob, IsNullable = true, ColumnOrder = 130)]
    public byte[]? BlobValue { get; set; }

    [EntityPropertyInfo(ColumnName = "ClobValue", DbType = PropertyDbType.Clob, IsNullable = true, ColumnOrder = 140)]
    public string? ClobValue { get; set; }

    [EntityPropertyInfo(ColumnName = "NumericValue", DbType = PropertyDbType.Numeric, NumericPrecision = 10, NumericScale = 2, ColumnOrder = 150)]
    public double NumericValue { get; set; }
}
