using System;
using System.Linq;

namespace Hector
{
    public static class MiscExtensionMethods
    {
        public static T ConvertTo<T>(this object value, IFormatProvider? provider = null) =>
            (T)value.ConvertTo(typeof(T), provider);

        public static object ConvertTo(this object value, Type typeTo, IFormatProvider? provider = null)
        {
            typeTo = Nullable.GetUnderlyingType(typeTo) ?? typeTo;

            if (value == null || DBNull.Value.Equals(value))
            {
                throw new ArgumentNullException(nameof(value));
            }

            if (typeTo.IsInstanceOfType(value))
            {
                return value;
            }

            if (typeTo.IsEnum)
            {
                if (value is string name)
                {
                    return name.TryParseToEnum(typeTo, out object? member)
                        ? member!
                        : throw new ArgumentException($"'{name}' is not a member of {typeTo.Name}", nameof(value));
                }

                if (value is sbyte or byte or short or ushort or int or uint or long or ulong)
                {
                    // converting to the underlying type first makes a number out of its range throw instead of being truncated
                    return Enum.ToObject(typeTo, Convert.ChangeType(value, Enum.GetUnderlyingType(typeTo), provider));
                }
            }

            if (typeTo == typeof(Guid) && value is string guid)
            {
                return Guid.Parse(guid);
            }

            object retValue = Convert.ChangeType(value, typeTo, provider);
            return retValue;
        }

        public static bool TryConvertTo<T>(this object value, out T? convertedValue, IFormatProvider? provider = null)
        {
            convertedValue = default;

            if (TryConvertTo(value, typeof(T), out object? convertedRawValue, provider))
            {
                convertedValue = (T)convertedRawValue!;
                return true;
            }

            return false;
        }

        public static bool TryConvertTo(this object value, Type typeTo, out object? convertedValue, IFormatProvider? provider = null)
        {
            convertedValue = default;

            if (value is null || DBNull.Value.Equals(value))
            {
                return false;
            }

            try
            {
                convertedValue = value.ConvertTo(typeTo, provider);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static T? ToEnum<T>(this string s, bool ignoreCase = false, T? failureValue = default, bool allowNumbers = false)
            where T : struct, Enum
        {
            if (!s.TryParseToEnum(out T result, ignoreCase, allowNumbers))
            {
                return failureValue ?? null;
            }

            return result;
        }

        public static bool TryParseToEnum<T>(this string s, out T value, bool ignoreCase = false, bool allowNumbers = false)
            where T : struct, Enum
        {
            bool parsed = s.TryParseToEnum(typeof(T), out object? result, ignoreCase, allowNumbers);
            value = parsed ? (T)result! : default;

            return parsed;
        }

        public static bool TryParseToEnum(this string s, Type enumType, out object? value, bool ignoreCase = false, bool allowNumbers = false)
        {
            value = null;

            if (string.IsNullOrWhiteSpace(s))
            {
                return false;
            }

            // Enum.TryParse also accepts a number written as text
            char first = s.TrimStart()[0];
            if (!allowNumbers && (char.IsAsciiDigit(first) || first is '-' or '+'))
            {
                return false;
            }

            if (!Enum.TryParse(enumType, s, ignoreCase, out object? parsed))
            {
                return false;
            }

            // Enum.TryParse also accepts numbers that match no member, and combines comma-separated names of any enum
            bool isMember = enumType.IsDefined(typeof(FlagsAttribute), false)
                ? IsFlagsValue(enumType, parsed!)
                : !s.Contains(',') && Enum.IsDefined(enumType, parsed!);

            if (isMember)
            {
                value = parsed;
            }

            return isMember;
        }

        private static bool IsFlagsValue(Type enumType, object value)
        {
            if (Enum.IsDefined(enumType, value))
            {
                return true;
            }

            ulong bits = ToBits(value);
            ulong combined =
                Enum.GetValues(enumType)
                    .Cast<object>()
                    .Select(ToBits)
                    .Where(member => (member & bits) == member)
                    .Aggregate(0UL, (result, member) => result | member);

            return bits != 0 && combined == bits;
        }

        // the underlying type of an enum can be signed, and only ulong does not fit in a long
        private static ulong ToBits(object value) =>
            Convert.GetTypeCode(value) == TypeCode.UInt64
                ? Convert.ToUInt64(value)
                : unchecked((ulong)Convert.ToInt64(value));
    }
}
