using FluentAssertions;
using Hector.Data.DataReaders;
using Hector.Data.Entities;
using Hector.Data.Entities.Attributes;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Hector.Data.Tests.DataReaders;

public class ReaderItem : IBaseEntity
{
    [EntityPropertyInfo(DbType = PropertyDbType.Integer, ColumnOrder = 1)]
    public int Id { get; set; }

    [EntityPropertyInfo(DbType = PropertyDbType.String, ColumnOrder = 2)]
    public string? Name { get; set; }

    [EntityPropertyInfo(DbType = PropertyDbType.ByteArray, ColumnOrder = 3)]
    public byte[]? Data { get; set; }
}

public abstract class BaseDbDataReaderTests
{
    protected abstract EnumerableDbDataReader<ReaderItem> NewReader(params ReaderItem[] items);

    [Fact]
    public void Read_SeveralItems_ReadsThemInOrderThenReturnsFalse()
    {
        using EnumerableDbDataReader<ReaderItem> reader = NewReader(new ReaderItem { Id = 1 }, new ReaderItem { Id = 2 });
        List<int> ids = [];

        while (reader.Read())
        {
            ids.Add(reader.GetInt32(0));
        }

        ids.Should().Equal(1, 2);
        reader.Read().Should().BeFalse();
    }

    [Fact]
    public void Read_EmptySource_ReturnsFalse()
    {
        using EnumerableDbDataReader<ReaderItem> reader = NewReader();

        reader.Read().Should().BeFalse();
    }

    [Fact]
    public void Values_ByOrdinalAndByName_ReturnTheProperties()
    {
        using EnumerableDbDataReader<ReaderItem> reader = NewReader(new ReaderItem { Id = 1, Name = "Ada" });
        reader.Read();

        reader.FieldCount.Should().Be(3);
        reader.GetName(1).Should().Be("Name");
        reader.GetOrdinal("Name").Should().Be(1);
        reader.GetValue(1).Should().Be("Ada");
        reader[1].Should().Be("Ada");
        reader["Name"].Should().Be("Ada");
    }

    [Fact]
    public void GetValues_ArrayShorterThanTheFields_FillsWhatFits()
    {
        using EnumerableDbDataReader<ReaderItem> reader = NewReader(new ReaderItem { Id = 1, Name = "Ada" });
        reader.Read();
        object[] values = new object[2];

        int copied = reader.GetValues(values);

        copied.Should().Be(2);
        values.Should().Equal(1, "Ada");
    }

    [Fact]
    public void GetBytes_FromAnOffset_CopiesTheBytes()
    {
        using EnumerableDbDataReader<ReaderItem> reader = NewReader(new ReaderItem { Data = [1, 2, 3, 4, 5] });
        reader.Read();
        byte[] buffer = new byte[4];

        long copied = reader.GetBytes(2, 2, buffer, 1, 2);

        copied.Should().Be(2);
        buffer.Should().Equal(0, 3, 4, 0);
    }

    [Fact]
    public void GetChars_FromAnOffset_CopiesTheChars()
    {
        using EnumerableDbDataReader<ReaderItem> reader = NewReader(new ReaderItem { Name = "abcde" });
        reader.Read();
        char[] buffer = ['-', '-', '-', '-'];

        long copied = reader.GetChars(1, 2, buffer, 1, 2);

        copied.Should().Be(2);
        buffer.Should().Equal('-', 'c', 'd', '-');
    }

    [Fact]
    public void GetOrdinal_UnknownName_ThrowsIndexOutOfRangeException()
    {
        using EnumerableDbDataReader<ReaderItem> reader = NewReader();

        Action act = () => reader.GetOrdinal("Unknown");

        act.Should().Throw<IndexOutOfRangeException>();
    }

    [Fact]
    public void Indexer_UnknownName_ThrowsIndexOutOfRangeException()
    {
        using EnumerableDbDataReader<ReaderItem> reader = NewReader(new ReaderItem());
        reader.Read();

        Func<object> act = () => reader["Unknown"];

        act.Should().Throw<IndexOutOfRangeException>();
    }

    [Fact]
    public void GetValue_NullProperty_ReturnsDBNull()
    {
        using EnumerableDbDataReader<ReaderItem> reader = NewReader(new ReaderItem());
        reader.Read();

        reader.GetValue(1).Should().Be(DBNull.Value);
    }

    [Fact]
    public void IsDBNull_NullProperty_ReturnsTrue()
    {
        using EnumerableDbDataReader<ReaderItem> reader = NewReader(new ReaderItem());
        reader.Read();

        reader.IsDBNull(1).Should().BeTrue();
    }

    [Fact]
    public void GetChars_NullProperty_ReturnsZero()
    {
        using EnumerableDbDataReader<ReaderItem> reader = NewReader(new ReaderItem());
        reader.Read();

        reader.GetChars(1, 0, new char[1], 0, 1).Should().Be(0);
    }

    [Fact]
    public void NextResult_SingleResult_ReturnsFalse()
    {
        using EnumerableDbDataReader<ReaderItem> reader = NewReader(new ReaderItem());

        reader.NextResult().Should().BeFalse();
    }

    [Fact]
    public void HasRows_WithItems_ReturnsTrueWithoutConsumingThem()
    {
        using EnumerableDbDataReader<ReaderItem> reader = NewReader(new ReaderItem { Id = 1 });

        reader.HasRows.Should().BeTrue();
        reader.Read().Should().BeTrue();
        reader.GetInt32(0).Should().Be(1);
    }

    [Fact]
    public void HasRows_EmptySource_ReturnsFalse()
    {
        using EnumerableDbDataReader<ReaderItem> reader = NewReader();

        reader.HasRows.Should().BeFalse();
        reader.Read().Should().BeFalse();
    }

    [Fact]
    public void HasRows_AfterReadingEveryRow_StaysTrue()
    {
        using EnumerableDbDataReader<ReaderItem> reader = NewReader(new ReaderItem { Id = 1 }, new ReaderItem { Id = 2 });

        while (reader.Read())
        {
        }

        reader.HasRows.Should().BeTrue();
    }
}

public class EnumerableDbDataReaderTests : BaseDbDataReaderTests
{
    protected override EnumerableDbDataReader<ReaderItem> NewReader(params ReaderItem[] items) =>
        new(items.Select(x => x));
}
