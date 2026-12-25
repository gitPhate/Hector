using System;

namespace Hector
{
    public static class MiscExtensionMethods
    {
        public static T ConvertTo<T>(this object value) =>
            (T)value.ConvertTo(typeof(T));

        public static object ConvertTo(this object value, Type typeTo, IFormatProvider? provider = null)
        {
            typeTo = Nullable.GetUnderlyingType(typeTo) ?? typeTo;

            if (value == null || DBNull.Value.Equals(value))
            {
                throw new ArgumentNullException(nameof(value));
            }

            if (value.GetType() == typeTo)
            {
                return value;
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

        public static T? ToEnum<T>(this string s, bool ignoreCase = false, T? failureValue = default)
            where T : struct
        {
            if (!s.TryParseToEnum(out T result, ignoreCase))
            {
                return failureValue ?? null;
            }

            return result;
        }

        public static bool TryParseToEnum<T>(this string s, out T value, bool ignoreCase = false, bool allowNumbers = false)
            where T : struct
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

            // Enum.TryParse also accepts a number written as text, even one that matches no member
            char first = s.TrimStart()[0];
            if (!allowNumbers && (char.IsAsciiDigit(first) || first is '-' or '+'))
            {
                return false;
            }

            return Enum.TryParse(enumType, s, ignoreCase, out value);
        }
    }
}
