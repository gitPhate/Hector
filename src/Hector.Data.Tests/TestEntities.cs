using Hector.Data.Entities;
using Hector.Data.Entities.Attributes;

namespace Hector.Data.Tests;

[EntityInfo(TableName = "person")]
public class Person : IBaseEntity
{
    [EntityPropertyInfo(ColumnName = "Id", DbType = PropertyDbType.Integer, IsPrimaryKey = true, ColumnOrder = 1)]
    public int Id { get; set; }

    [EntityPropertyInfo(ColumnName = "Name", DbType = PropertyDbType.String, IsNullable = true, ColumnOrder = 2)]
    public string? Name { get; set; }
}

[EntityInfo(TableName = "article")]
public class Article : IBaseEntity
{
    // Declared out of ColumnOrder on purpose
    [EntityPropertyInfo(ColumnName = "article_price", DbType = PropertyDbType.Numeric, NumericPrecision = 12, NumericScale = 3, IsNullable = true, ColumnOrder = 3)]
    public decimal? Price { get; set; }

    [EntityPropertyInfo(ColumnName = "article_code", DbType = PropertyDbType.String, MaxLength = 10, IsPrimaryKey = true, ColumnOrder = 1)]
    public string Code { get; set; } = string.Empty;

    [EntityPropertyInfo(DbType = PropertyDbType.Integer, ColumnOrder = 2)]
    public int Quantity { get; set; }

    public string? NotMapped { get; set; }
}
