using ClosedXML.Excel;
using System;
using System.IO;

namespace Hector.Excel.Tests.Fixtures;

static class Workbooks
{
    /// <summary>An in-memory xlsx workbook with one "label" sheet per name: the header "Label" and the sheet name below it.</summary>
    public static MemoryStream LabelSheets(params string[] sheetNames) =>
        Build(package =>
        {
            foreach (string sheetName in sheetNames)
            {
                IXLWorksheet sheet = package.Worksheets.Add(sheetName);
                sheet.Cell(1, 1).Value = "Label";
                sheet.Cell(2, 1).Value = sheetName;
            }
        });

    /// <summary>Opens a copy of what was written, leaving <paramref name="written"/> as it is.</summary>
    public static XLWorkbook Reopen(MemoryStream written) => new(new MemoryStream(written.ToArray()));

    public static MemoryStream Build(Action<XLWorkbook> fill)
    {
        MemoryStream stream = new();
        using (XLWorkbook package = new())
        {
            fill(package);
            package.SaveAs(stream);
        }

        stream.Position = 0;
        return stream;
    }
}
