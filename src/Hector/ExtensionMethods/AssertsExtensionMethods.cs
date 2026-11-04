using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace Hector
{
    public static class AssertsExtensionMethods
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static T GetNonNullOrThrow<T>(
            this T? item,
            [CallerArgumentExpression(nameof(item))] string paramName = "") =>
            item ?? throw new ArgumentNullException(paramName);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static T GetNonNullOrThrow<T>(
            this T? item,
            [CallerArgumentExpression(nameof(item))] string paramName = "") where T : struct =>
            item ?? throw new ArgumentNullException(paramName);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static T GetNonNullOrThrow<T>(this T? item, Func<Exception> exFactory) =>
            item ?? throw exFactory();

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static T GetNonNullOrThrow<T>(this T? item, Func<Exception> exFactory) where T : struct =>
            item ?? throw exFactory();

        public static T? GetValidatedOrThrow<T>(this T? item, Func<T?, bool> validator, [CallerMemberName] string methodName = "")
        {
            if (!validator(item))
            {
                throw new ArgumentException(methodName);
            }

            return item;
        }

        public static string GetTextOrThrow(this string? item, [CallerMemberName] string methodName = "")
        {
            if (!string.IsNullOrEmpty(item))
            {
                return item;
            }

            throw new ArgumentException(methodName + " is null or empty");
        }
    }
}
