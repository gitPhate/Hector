using FluentAssertions;
using Hector.Data.Tests.TestDoubles;
using Hector.Testing;
using System;
using System.Data;

namespace Hector.Data.Tests;

public class BaseAsyncDaoHelperTests
{
    [Theory]
    [InlineData("CODE", "[CODE]")]
    [InlineData("[CODE]", "[CODE]")]
    [InlineData(" CODE ", "[CODE]")]
    [InlineData("", "")]
    [InlineData("  ", "")]
    [InlineData(null, "")]
    public void EscapeValue_Value_ReturnsTheEscapedIdentifier(string? value, string expected) =>
        new TestAsyncDaoHelper(false).EscapeValue(value).Should().Be(expected);

    [Theory]
    [InlineData("CODE", "CODE")]
    [InlineData(null, "")]
    public void EscapeValue_IgnoreEscape_ReturnsTheValue(string? value, string expected) =>
        new TestAsyncDaoHelper(true).EscapeValue(value).Should().Be(expected);

    [Fact]
    public void BuildParameterName_NameOrIndex_ReturnsThePrefixedName()
    {
        TestAsyncDaoHelper helper = new(false);

        helper.BuildParameterName("Code").Should().Be("@PCode");
        helper.BuildParameterName(3).Should().Be("@P3");
    }

    [Theory]
    [InlineData(typeof(long), DbType.Int64)]
    [InlineData(typeof(long?), DbType.Int64)]
    [InlineData(typeof(ulong), DbType.UInt64)]
    [InlineData(typeof(ulong?), DbType.UInt64)]
    [InlineData(typeof(int), DbType.Int32)]
    [InlineData(typeof(int?), DbType.Int32)]
    [InlineData(typeof(uint), DbType.UInt32)]
    [InlineData(typeof(uint?), DbType.UInt32)]
    [InlineData(typeof(short), DbType.Int16)]
    [InlineData(typeof(short?), DbType.Int16)]
    [InlineData(typeof(ushort), DbType.UInt16)]
    [InlineData(typeof(ushort?), DbType.UInt16)]
    [InlineData(typeof(float), DbType.Single)]
    [InlineData(typeof(float?), DbType.Single)]
    [InlineData(typeof(double), DbType.Double)]
    [InlineData(typeof(double?), DbType.Double)]
    [InlineData(typeof(decimal), DbType.Decimal)]
    [InlineData(typeof(decimal?), DbType.Decimal)]
    [InlineData(typeof(bool), DbType.Boolean)]
    [InlineData(typeof(bool?), DbType.Boolean)]
    [InlineData(typeof(char), DbType.String)]
    [InlineData(typeof(char?), DbType.String)]
    [InlineData(typeof(char[]), DbType.String)]
    [InlineData(typeof(string), DbType.String)]
    [InlineData(typeof(byte[]), DbType.Binary)]
    [InlineData(typeof(object), DbType.Object)]
    [InlineData(typeof(DateTime), DbType.DateTime)]
    [InlineData(typeof(DateTimeOffset), DbType.DateTimeOffset)]
    [InlineData(typeof(TimeSpan), DbType.Time)]
    [InlineData(typeof(Guid), DbType.Guid)]
    public void MapTypeToDbType_SupportedType_ReturnsTheDbType(Type type, DbType expected) =>
        BaseAsyncDaoHelper.MapTypeToDbType(type).Should().Be(expected);

    // Bug #154
    [Theory]
    [InlineData(typeof(byte))]
    [InlineData(typeof(byte?))]
    [Trait(TestTraits.Category, TestTraits.Categories.KnownBug)]
    public void MapTypeToDbType_Byte_ReturnsByte(Type type) =>
        BaseAsyncDaoHelper.MapTypeToDbType(type).Should().Be(DbType.Byte);

    [Fact]
    public void MapTypeToDbType_UnsupportedType_ThrowsNotSupportedException()
    {
        Action act = () => BaseAsyncDaoHelper.MapTypeToDbType(typeof(Version));

        act.Should().Throw<NotSupportedException>();
    }
}
