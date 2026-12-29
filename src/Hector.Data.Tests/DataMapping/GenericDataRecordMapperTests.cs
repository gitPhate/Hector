using FluentAssertions;
using Hector.Data.DataMapping;
using Hector.Data.Entities;
using Hector.Data.Entities.Attributes;
using Hector.Testing;
using NSubstitute;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;

namespace Hector.Data.Tests.DataMapping;

public class GenericDataRecordMapperTests
{
    public class CaseCandidates : IBaseEntity
    {
        [EntityPropertyInfo(ColumnName = "CODE", DbType = PropertyDbType.String, ColumnOrder = 1)]
        public string? Upper { get; set; }

        [EntityPropertyInfo(ColumnName = "Code", DbType = PropertyDbType.String, ColumnOrder = 2)]
        public string? Mixed { get; set; }
    }

    public class NoColumnName : IBaseEntity
    {
        [EntityPropertyInfo(DbType = PropertyDbType.String)]
        public string? Label { get; set; }
    }

    public class NotAnEntity
    {
        public int Id { get; set; }
    }

    private static T Map<T>(params (string Column, object Value)[] cells)
    {
        using DataTable table = new();

        foreach ((string column, object value) in cells)
        {
            table.Columns.Add(column, value == DBNull.Value ? typeof(object) : value.GetType());
        }

        table.Rows.Add(cells.Select(x => x.Value).ToArray());

        using DataTableReader reader = table.CreateDataReader();
        reader.Read();

        return new GenericDataRecordMapper<T>().Build(reader);
    }

    // A DataTable cannot hold two columns with the same name, a query result can
    private static IDataRecord NewRecord(params (string Column, object Value)[] cells)
    {
        IDataRecord record = Substitute.For<IDataRecord>();
        record.FieldCount.Returns(cells.Length);
        record.GetName(Arg.Any<int>()).Returns(x => cells[x.Arg<int>()].Column);
        record
            .GetValues(Arg.Any<object[]>())
            .Returns(x =>
            {
                cells.Select(y => y.Value).ToArray().CopyTo(x.Arg<object[]>(), 0);
                return cells.Length;
            });

        return record;
    }

    [Fact]
    public void Build_SingleValue_ReturnsTheValue() =>
        Map<string>(("Name", "Ada")).Should().Be("Ada");

    [Fact]
    public void Build_SingleValueOfAnotherNumericType_ConvertsIt() =>
        Map<long>(("Total", 42)).Should().Be(42L);

    [Fact]
    public void Build_Entity_FillsThePropertiesByColumnName() =>
        Map<Person>(("Id", 1), ("Name", "Ada"))
            .Should().BeEquivalentTo(new Person { Id = 1, Name = "Ada" });

    [Fact]
    public void Build_EntityColumnOfAnotherNumericType_ConvertsIt() =>
        Map<Person>(("Id", 7m)).Id.Should().Be(7);

    [Fact]
    public void Build_ColumnNotInTheEntity_IgnoresIt() =>
        Map<Person>(("Id", 1), ("Other", "x"))
            .Should().BeEquivalentTo(new Person { Id = 1 });

    [Fact]
    public void Build_Tuple_FillsTheElementsByPosition() =>
        Map<Tuple<int, string>>(("a", 1), ("b", "Ada"))
            .Should().Be(Tuple.Create(1, "Ada"));

    [Fact]
    public void Build_ValueTupleWithNumericConversion_FillsTheElementsByPosition() =>
        Map<(long, decimal)>(("a", 1), ("b", 2))
            .Should().Be((1L, 2m));

    [Fact]
    public void Build_TupleOfValuesAndEntity_GivesEachElementItsColumns()
    {
        (int Total, Person Person, string Note) result = Map<(int, Person, string)>(("Total", 5), ("Id", 1), ("Name", "Ada"), ("Note", "n"));

        result.Total.Should().Be(5);
        result.Person.Should().BeEquivalentTo(new Person { Id = 1, Name = "Ada" });
        result.Note.Should().Be("n");
    }

    // Bug #145
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public void Build_TupleValueSharingAnEntityColumnName_DoesNotOverwriteTheEntity()
    {
        IDataRecord record = NewRecord(("Id", 1), ("Name", "Ada"), ("Id", 5));

        (Person Person, int OtherId) result = new GenericDataRecordMapper<(Person, int)>().Build(record);

        result.OtherId.Should().Be(5);
        result.Person.Id.Should().Be(1);
    }

    [Fact]
    public void Build_NullIntoNullableProperty_SetsNull() =>
        Map<Person>(("Id", 1), ("Name", DBNull.Value)).Name.Should().BeNull();

    [Fact]
    public void Build_NullIntoNullableTupleElement_ReturnsNull() =>
        Map<(int, int?)>(("a", 1), ("b", DBNull.Value))
            .Should().Be((1, (int?)null));

    // Bug #146
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public void Build_NullIntoSingleString_ReturnsNull() =>
        Map<string>(("Name", DBNull.Value)).Should().BeNull();

    // Bug #146
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public void Build_NullIntoSingleNullableInt_ReturnsNull() =>
        Map<int?>(("Total", DBNull.Value)).Should().BeNull();

    // Bug #147
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public void Build_NullIntoSingleInt_ThrowsNamingTheColumn()
    {
        Action act = () => Map<int>(("Total", DBNull.Value));

        act.Should().Throw<Exception>().WithMessage("*Total*");
    }

    // Bug #147
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public void Build_NullIntoIntProperty_ThrowsNamingTheColumn()
    {
        Action act = () => Map<Person>(("Id", DBNull.Value));

        act.Should().Throw<Exception>().WithMessage("*Id*");
    }

    // Bug #147
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public void Build_NullIntoIntTupleElement_ThrowsNamingTheColumn()
    {
        Action act = () => Map<(int, int)>(("First", 1), ("Second", DBNull.Value));

        act.Should().Throw<Exception>().WithMessage("*Second*");
    }

    // Bug #148
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public void Build_ColumnDifferingFromColumnNameOnlyInCase_IsMapped() =>
        Map<Person>(("ID", 1), ("name", "Ada"))
            .Should().BeEquivalentTo(new Person { Id = 1, Name = "Ada" });

    // Bug #148
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public void Build_ColumnDifferingFromPropertyNameOnlyInCase_IsMapped() =>
        Map<NoColumnName>(("label", "x")).Label.Should().Be("x");

    [Fact]
    public void Build_ExactColumnBeforeAnotherCase_UsesTheExactMatch() =>
        Map<NoColumnName>(("Label", "exact"), ("label", "other")).Label.Should().Be("exact");

    [Fact]
    public void Build_ExactColumnAfterAnotherCase_UsesTheExactMatch() =>
        Map<NoColumnName>(("label", "other"), ("Label", "exact")).Label.Should().Be("exact");

    [Fact]
    public void Build_TwoPropertiesForOneColumn_UsesTheExactMatch() =>
        Map<CaseCandidates>(("Code", "x"))
            .Should().BeEquivalentTo(new CaseCandidates { Mixed = "x" });

    [Fact]
    public void Build_DictionaryType_ThrowsNotSupportedException()
    {
        Action act = () => Map<Dictionary<string, object>>(("Id", 1));

        act.Should().Throw<NotSupportedException>();
    }

    [Fact]
    public void Build_TypeThatIsNotAnEntity_ThrowsNotSupportedException()
    {
        Action act = () => Map<NotAnEntity>(("Id", 1));

        act.Should().Throw<NotSupportedException>();
    }
}
