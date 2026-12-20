using Hector.Data.Entities;
using Hector.Data.Entities.Attributes;

namespace Hector.Data.PostgreSQL.Tests
{
    [EntityInfo(Alias = "a", TableName = "ALL_KEYS")]
    public class AllKeysItem : IBaseEntity
    {
        [EntityPropertyInfo(ColumnName = "ID", DbType = PropertyDbType.Long, IsPrimaryKey = true, ColumnOrder = 10)]
        public long Id { get; set; }

        [EntityPropertyInfo(ColumnName = "KIND", DbType = PropertyDbType.Integer, IsPrimaryKey = true, ColumnOrder = 20)]
        public int Kind { get; set; }
    }

    [EntityInfo(Alias = "n", TableName = "NO_KEY")]
    public class NoKeyItem : IBaseEntity
    {
        [EntityPropertyInfo(ColumnName = "CODE", DbType = PropertyDbType.String, MaxLength = 5, ColumnOrder = 10)]
        public string? Code { get; set; }
    }

    [EntityInfo(Alias = "t", TableName = "TYPES")]
    public class TypesItem : IBaseEntity
    {
        [EntityPropertyInfo(ColumnName = "ID", DbType = PropertyDbType.Long, IsPrimaryKey = true, ColumnOrder = 10)]
        public long Id { get; set; }

        [EntityPropertyInfo(ColumnName = "FLAGS", DbType = PropertyDbType.Byte, IsNullable = true, ColumnOrder = 20)]
        public byte? Flags { get; set; }

        [EntityPropertyInfo(ColumnName = "PAYLOAD", DbType = PropertyDbType.ByteArray, IsNullable = true, ColumnOrder = 30)]
        public byte[]? Payload { get; set; }
    }

    [EntityInfo(Alias = "b", TableName = "BULK")]
    public class BulkItem : IBaseEntity
    {
        [EntityPropertyInfo(ColumnName = "ID", DbType = PropertyDbType.Long, IsNullable = false, IsPrimaryKey = true, ColumnOrder = 10)]
        public long Id { get; set; }

        [EntityPropertyInfo(ColumnName = "CODE", DbType = PropertyDbType.String, MaxLength = 5, IsNullable = false, ColumnOrder = 20)]
        public string? Code { get; set; }
    }
}
