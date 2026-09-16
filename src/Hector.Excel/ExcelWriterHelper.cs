using System;
using System.Collections.Generic;

namespace Hector.Excel
{
    internal static class ExcelWriterHelper
    {
        internal static readonly Dictionary<Type, string> TypeFormatMap =
            new()
            {
                { typeof(decimal), "#,##0.00" },
                { typeof(DateTime), "yyyy-MM-dd" },
                { typeof(DateTime?), "yyyy-MM-dd" },
            };
    }
}
