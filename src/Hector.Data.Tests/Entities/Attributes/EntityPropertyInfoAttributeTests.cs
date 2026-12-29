using FluentAssertions;
using Hector.Data.Entities;
using Hector.Data.Entities.Attributes;
using Hector.Testing;
using System;

namespace Hector.Data.Tests.Entities.Attributes;

public class EntityPropertyInfoAttributeTests
{
    public class MaxLengthFirst : IBaseEntity
    {
        [EntityPropertyInfo(MaxLength = 5, DbType = PropertyDbType.String)]
        public string? Value { get; set; }
    }

    public class NumericPrecisionFirst : IBaseEntity
    {
        [EntityPropertyInfo(NumericPrecision = 5, DbType = PropertyDbType.Numeric)]
        public decimal Value { get; set; }
    }

    public class NumericScaleFirst : IBaseEntity
    {
        [EntityPropertyInfo(NumericScale = 2, DbType = PropertyDbType.Numeric)]
        public decimal Value { get; set; }
    }

    // Bug #153
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public void MaxLength_DeclaredBeforeDbType_IsAccepted() =>
        EntityHelper.GetEntityPropertyInfoList<MaxLengthFirst>()
            .Should().ContainSingle().Which.MaxLength.Should().Be(5);

    // Bug #153
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public void NumericPrecision_DeclaredBeforeDbType_IsAccepted() =>
        EntityHelper.GetEntityPropertyInfoList<NumericPrecisionFirst>()
            .Should().ContainSingle().Which.NumericPrecision.Should().Be(5);

    // Bug #153
    [Fact]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public void NumericScale_DeclaredBeforeDbType_IsAccepted() =>
        EntityHelper.GetEntityPropertyInfoList<NumericScaleFirst>()
            .Should().ContainSingle().Which.NumericScale.Should().Be(2);

    [Fact]
    public void MaxLength_NonStringType_ThrowsNotSupportedException()
    {
        Func<EntityPropertyInfoAttribute> act = () => new() { DbType = PropertyDbType.Integer, MaxLength = 5 };

        act.Should().Throw<NotSupportedException>();
    }

    [Fact]
    public void NumericPrecision_NonNumericType_ThrowsNotSupportedException()
    {
        Func<EntityPropertyInfoAttribute> act = () => new() { DbType = PropertyDbType.Integer, NumericPrecision = 5 };

        act.Should().Throw<NotSupportedException>();
    }

    [Fact]
    public void NumericScale_NonNumericType_ThrowsNotSupportedException()
    {
        Func<EntityPropertyInfoAttribute> act = () => new() { DbType = PropertyDbType.Decimal, NumericScale = 2 };

        act.Should().Throw<NotSupportedException>();
    }
}
