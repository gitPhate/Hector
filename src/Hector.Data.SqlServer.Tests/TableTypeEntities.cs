using Hector.Data.Entities;
using Hector.Data.Entities.Attributes;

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
