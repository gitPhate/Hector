using System;

namespace Hector.Excel
{
    // Excel refuses to open a workbook whose sheet name breaks any of these rules, and SpreadCheetah only enforces some of them.
    internal static class ExcelSheetName
    {
        private const int MaxLength = 31;

        private static readonly char[] ForbiddenCharacters = [':', '\\', '/', '?', '*', '[', ']'];

        public static void Validate(string sheetName)
        {
            if (string.IsNullOrWhiteSpace(sheetName))
            {
                throw new ArgumentException("The sheet name cannot be empty or whitespace.", nameof(sheetName));
            }

            if (sheetName.Length > MaxLength)
            {
                throw new ArgumentException($"The sheet name '{sheetName}' is longer than {MaxLength} characters.", nameof(sheetName));
            }

            int forbiddenIndex = sheetName.IndexOfAny(ForbiddenCharacters);

            if (forbiddenIndex >= 0)
            {
                throw new ArgumentException($"The sheet name '{sheetName}' contains the character '{sheetName[forbiddenIndex]}', which Excel does not allow.", nameof(sheetName));
            }

            if (sheetName[0] == '\'' || sheetName[sheetName.Length - 1] == '\'')
            {
                throw new ArgumentException($"The sheet name '{sheetName}' cannot start or end with an apostrophe.", nameof(sheetName));
            }

            if (string.Equals(sheetName, "History", StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException("'History' is a name Excel reserves, so it cannot be used as a sheet name.", nameof(sheetName));
            }
        }
    }
}
