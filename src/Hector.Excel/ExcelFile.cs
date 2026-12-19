using OfficeOpenXml;
using Hector.Reflection;
using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

namespace Hector.Excel
{
    public class ExcelFile : IDisposable
    {
        private readonly ExcelPackage _excelPackage;
        private readonly ExcelWriterOptions _options;
        private readonly List<ExcelWorksheet> _worksheets = [];

        internal ExcelFile(Stream stream, ExcelWriterOptions options)
        {
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            ExcelPackage excelPackage = new(stream);

            //Set some properties of the Excel document
            excelPackage.Workbook.Properties.Author = options.Author;
            excelPackage.Workbook.Properties.Title = options.Title;
            excelPackage.Workbook.Properties.Created = DateTime.Now;

            _excelPackage = excelPackage;
            _options = options;
        }

        public ExcelSheet CreateExcelSheet(string name, DataColumn[] columns, string[]? propertiesToExclude = null)
        {
            HashSet<string> propertiesToExcludeSet = new(propertiesToExclude.ToEmptyIfNull(), StringComparer.OrdinalIgnoreCase);

            string[] columnList =
                columns
                    .Select(x => x.ColumnName)
                    .Where(x => !propertiesToExcludeSet.Contains(x))
                    .ToArray();

            ExcelWorksheet worksheet = CreateExcelWorksheet(name, columnList);

            return new ExcelSheet(name, worksheet, _options, [], columnList);
        }

        public ExcelSheet CreateExcelSheet<T>(string name, string[]? propertiesToExclude = null)
        {
            PropertyInfo[] properties = typeof(T).GetHierarchicalOrderedPropertyList(propertiesToExclude);

            string[] headerColumns =
                properties
                    .Select(x => x.Name)
                    .ToArray();

            ExcelWorksheet worksheet = CreateExcelWorksheet(name, headerColumns);

            return new ExcelSheet(name, worksheet, _options, properties, []);
        }

        private ExcelWorksheet CreateExcelWorksheet(string name, string[] headerColumns)
        {
            if (_excelPackage is null)
            {
                throw new NotSupportedException("Please open the excel package first");
            }

            ExcelWorksheet worksheet = _excelPackage.Workbook.Worksheets.Add(name);
            _worksheets.Add(worksheet);

            if (_options.CreateHeaderRow)
            {
                int excelColumn = 0;
                foreach (string column in headerColumns)
                {
                    using ExcelRange excelCell = worksheet.Cells[1, ++excelColumn];
                    excelCell.Value = column;
                }

                worksheet.Cells[1, 1, 1, worksheet.Dimension.End.Column].AutoFilter = _options.AutoFilterHeader;
            }

            return worksheet;
        }

        public async Task SaveAsync()
        {
            if (_excelPackage is null)
            {
                throw new NotSupportedException("Please open the excel package first");
            }

            await _excelPackage.SaveAsync().ConfigureAwait(false);
        }

        public void Dispose()
        {
            _worksheets.ForEach(x => x.Dispose());
            _worksheets.Clear();
            _excelPackage.Dispose();
        }
    }
}
