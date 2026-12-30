using Hector.Data.Entities;
using Hector.Data.Entities.Attributes;
using System;

namespace Hector.Data.Oracle.Tests.IntegrationTests;

[EntityInfo(TableName = "TextKeyRows")]
public class TextKeyRow : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "Code", DbType = PropertyDbType.String, MaxLength = 50, IsPrimaryKey = true, ColumnOrder = 10)]
    public string Code { get; set; } = string.Empty;

    [EntityPropertyInfo(ColumnName = "Note", DbType = PropertyDbType.String, MaxLength = 50, IsNullable = true, ColumnOrder = 20)]
    public string? Note { get; set; }
}

[EntityInfo(TableName = "CompositeKeyRows")]
public class CompositeKeyRow : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "Hash", DbType = PropertyDbType.ByteArray, IsPrimaryKey = true, ColumnOrder = 10)]
    public byte[] Hash { get; set; } = [];

    [EntityPropertyInfo(ColumnName = "Moment", DbType = PropertyDbType.DateTime, IsPrimaryKey = true, ColumnOrder = 20)]
    public DateTime Moment { get; set; }
}

[EntityInfo(TableName = "UntypedRows")]
public class UntypedRow : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "Id", IsPrimaryKey = true, ColumnOrder = 10)]
    public int Id { get; set; }
}
