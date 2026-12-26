using System;
using System.Globalization;
using System.IO;
using FluentAssertions;

namespace Hector.Tests.ExtensionMethods
{
    public class MiscExtensionMethodsTests
    {
        [Fact]
        public void ConvertTo_ConvertibleValue_ReturnsConvertedValue()
        {
            "42".ConvertTo<int>().Should().Be(42);
            42.ConvertTo(typeof(string)).Should().Be("42");
            1.ConvertTo(typeof(double)).Should().Be(1.0);
        }

        [Fact]
        public void ConvertTo_SameType_ReturnsSameInstance()
        {
            object value = "hector";

            value.ConvertTo(typeof(string)).Should().BeSameAs(value);
        }

        [Fact]
        public void ConvertTo_NullableTargetType_ReturnsUnderlyingType()
        {
            object result = "5".ConvertTo(typeof(int?));

            result.Should().BeOfType<int>().Which.Should().Be(5);
        }

        [Fact]
        public void ConvertTo_FormatProvider_UsesItsCulture()
        {
            "1,5".ConvertTo(typeof(double), new CultureInfo("it-IT")).Should().Be(1.5);
        }

        [Fact]
        public void ConvertTo_NullOrDbNull_ThrowsArgumentNullException()
        {
            Action nullAct = () => ((object)null!).ConvertTo(typeof(int));
            Action dbNullAct = () => DBNull.Value.ConvertTo(typeof(int));

            nullAct.Should().Throw<ArgumentNullException>();
            dbNullAct.Should().Throw<ArgumentNullException>();
        }

        [Fact]
        public void ConvertTo_NotConvertibleValue_ThrowsFormatException()
        {
            Action act = () => "abc".ConvertTo(typeof(int));

            act.Should().Throw<FormatException>();
        }

        [Fact]
        public void ConvertTo_AssignableValue_ReturnsSameInstance()
        {
            object guid = Guid.NewGuid();
            object stream = new MemoryStream();

            guid.ConvertTo(typeof(object)).Should().BeSameAs(guid);
            stream.ConvertTo(typeof(Stream)).Should().BeSameAs(stream);
            stream.ConvertTo(typeof(IDisposable)).Should().BeSameAs(stream);
        }

        [Theory]
        [InlineData((byte)6)]
        [InlineData(6)]
        [InlineData(6L)]
        [InlineData("Ram")]
        public void ConvertTo_IntegralNumberOrMemberName_ReturnsEnum(object value)
        {
            value.ConvertTo(typeof(DriveType)).Should().Be(DriveType.Ram);
            value.ConvertTo(typeof(DriveType?)).Should().Be(DriveType.Ram);
        }

        [Theory]
        [InlineData("Networ")]
        [InlineData("ram")]
        [InlineData("6")]
        [InlineData("-1")]
        [InlineData("")]
        public void ConvertTo_TextMatchingNoEnumMember_ThrowsArgumentException(string value)
        {
            Action act = () => value.ConvertTo(typeof(DriveType));

            act.Should().Throw<ArgumentException>();
        }

        [Fact]
        public void ConvertTo_NumberOutsideTheEnumUnderlyingType_ThrowsOverflowException()
        {
            Action act = () => (1L << 32).ConvertTo(typeof(DriveType));

            act.Should().Throw<OverflowException>();
        }

        [Fact]
        public void ConvertTo_String_ReturnsGuid()
        {
            Guid guid = Guid.NewGuid();
            string text = guid.ToString();

            text.ConvertTo(typeof(Guid)).Should().Be(guid);
            text.ConvertTo(typeof(Guid?)).Should().Be(guid);
        }

        [Fact]
        public void ConvertTo_InvalidGuidText_ThrowsFormatException()
        {
            Action act = () => "abc".ConvertTo(typeof(Guid));

            act.Should().Throw<FormatException>();
        }

        [Fact]
        public void TryConvertTo_ConvertibleValue_ReturnsTrueAndValue()
        {
            "42".TryConvertTo(out int value).Should().BeTrue();
            value.Should().Be(42);
        }

        [Fact]
        public void TryConvertTo_NotConvertibleValue_ReturnsFalseAndDefault()
        {
            "abc".TryConvertTo(out int value).Should().BeFalse();
            value.Should().Be(0);
        }

        [Fact]
        public void TryConvertTo_NullOrDbNull_ReturnsFalse()
        {
            ((object)null!).TryConvertTo(out int _).Should().BeFalse();
            DBNull.Value.TryConvertTo(out int _).Should().BeFalse();
        }

        [Fact]
        public void TryConvertTo_NullableTargetType_ReturnsUnderlyingValue()
        {
            "7".TryConvertTo(typeof(int?), out object? value).Should().BeTrue();
            value.Should().BeOfType<int>().Which.Should().Be(7);
        }

        [Fact]
        public void TryConvertTo_SameType_ReturnsSameInstance()
        {
            object source = "hector";

            source.TryConvertTo(typeof(string), out object? value).Should().BeTrue();
            value.Should().BeSameAs(source);
        }

        [Fact]
        public void TryConvertTo_FormatProvider_UsesItsCulture()
        {
            "1,5".TryConvertTo(out double value, new CultureInfo("it-IT")).Should().BeTrue();
            value.Should().Be(1.5);
            "1,5".TryConvertTo(typeof(double), out object? raw, new CultureInfo("it-IT")).Should().BeTrue();
            raw.Should().Be(1.5);
        }

        [Fact]
        public void ToEnum_KnownName_ReturnsValue()
        {
            "Network".ToEnum<DriveType>().Should().Be(DriveType.Network);
        }

        [Fact]
        public void ToEnum_UnknownName_ReturnsNull()
        {
            "Networ".ToEnum<DriveType>().Should().BeNull();
        }

        [Fact]
        public void ToEnum_UnknownNameWithFailureValue_ReturnsFailureValue()
        {
            "Networ".ToEnum<DriveType>(failureValue: DriveType.Fixed).Should().Be(DriveType.Fixed);
        }

        [Fact]
        public void ToEnum_DifferentCase_MatchesOnlyWhenIgnoreCase()
        {
            "network".ToEnum<DriveType>(ignoreCase: true).Should().Be(DriveType.Network);
            "network".ToEnum<DriveType>().Should().BeNull();
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void TryParseToEnum_NullOrBlank_ReturnsFalse(string? s)
        {
            s!.TryParseToEnum(out DriveType _).Should().BeFalse();
        }

        [Fact]
        public void TryParseToEnum_KnownName_ReturnsTrueAndValue()
        {
            "Network".TryParseToEnum(out DriveType value).Should().BeTrue();
            value.Should().Be(DriveType.Network);
        }

        [Fact]
        public void TryParseToEnum_UnknownName_ReturnsFalse()
        {
            "Networ".TryParseToEnum(out DriveType _).Should().BeFalse();
        }

        [Fact]
        public void TryParseToEnum_DifferentCase_MatchesOnlyWhenIgnoreCase()
        {
            "network".TryParseToEnum(out DriveType value, ignoreCase: true).Should().BeTrue();
            value.Should().Be(DriveType.Network);
            "network".TryParseToEnum(out DriveType _).Should().BeFalse();
        }

        [Theory]
        [InlineData("6")]
        [InlineData("99")]
        [InlineData(" -1")]
        [InlineData("+6")]
        public void TryParseToEnum_Number_ReturnsFalse(string s)
        {
            s.TryParseToEnum(out DriveType value).Should().BeFalse();
            value.Should().Be(default(DriveType));
            s.ToEnum<DriveType>().Should().BeNull();
        }

        [Theory]
        [InlineData("6", DriveType.Ram)]
        [InlineData("99", (DriveType)99)]
        public void TryParseToEnum_NumberWithAllowNumbers_ReturnsValue(string s, DriveType expected)
        {
            s.TryParseToEnum(out DriveType value, allowNumbers: true).Should().BeTrue();
            value.Should().Be(expected);
        }

        [Fact]
        public void TryParseToEnum_RuntimeType_ReturnsBoxedValue()
        {
            "Network".TryParseToEnum(typeof(DriveType), out object? value).Should().BeTrue();
            value.Should().Be(DriveType.Network);
        }

        [Fact]
        public void TryParseToEnum_RuntimeTypeUnknownName_ReturnsFalseAndNull()
        {
            "Networ".TryParseToEnum(typeof(DriveType), out object? value).Should().BeFalse();
            value.Should().BeNull();
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void TryParseToEnum_RuntimeTypeNullOrBlank_ReturnsFalseAndNull(string? s)
        {
            s!.TryParseToEnum(typeof(DriveType), out object? value).Should().BeFalse();
            value.Should().BeNull();
        }

        [Fact]
        public void TryParseToEnum_RuntimeTypeNumber_ReturnsFalseAndNull()
        {
            "6".TryParseToEnum(typeof(DriveType), out object? value).Should().BeFalse();
            value.Should().BeNull();
        }

        [Fact]
        public void TryParseToEnum_RuntimeTypeNumberWithAllowNumbers_ReturnsBoxedValue()
        {
            "6".TryParseToEnum(typeof(DriveType), out object? value, allowNumbers: true).Should().BeTrue();
            value.Should().Be(DriveType.Ram);
        }

        [Fact]
        public void TryParseToEnum_RuntimeTypeDifferentCase_MatchesOnlyWhenIgnoreCase()
        {
            "network".TryParseToEnum(typeof(DriveType), out object? value, ignoreCase: true).Should().BeTrue();
            value.Should().Be(DriveType.Network);
            "network".TryParseToEnum(typeof(DriveType), out object? _).Should().BeFalse();
        }

        [Theory]
        [InlineData(typeof(int))]
        [InlineData(typeof(DriveType?))]
        public void TryParseToEnum_RuntimeTypeThatIsNotAnEnum_ThrowsArgumentException(Type type)
        {
            Action act = () => "Network".TryParseToEnum(type, out object? _);

            act.Should().Throw<ArgumentException>();
        }
    }
}
