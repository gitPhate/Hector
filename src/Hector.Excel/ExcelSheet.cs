using OfficeOpenXml;
using OfficeOpenXml.Style.XmlAccess;
using Hector.Collections;
using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Reflection;

namespace Hector.Excel
{
    //This class does not implement IDisposable because you can't dispose ExcelWorksheet before saving ExcelPackage
    //The class ExcelFile will keep a reference of all created ExcelSheet and will dispose them
    public class ExcelSheet
    {
        private const string HyperLinkNamedStyle = "HyperLink";

        private readonly Type _nullType = typeof(ExcelCell);
        private readonly ExcelWorksheet _worksheet;
        private readonly ExcelWriterOptions _options;
        private readonly PropertyInfo[] _propertyInfoList;
        private readonly string[] _dataColumnList;

        private Dictionary<Type, string> _typeFormatMap = [];
        private int _excelRow, _excelColumn;

        internal string Name { get; }

        internal ExcelSheet(string name, ExcelWorksheet worksheet, ExcelWriterOptions options, PropertyInfo[] propertyInfoList, string[] dataColumnList)
        {
            _worksheet = worksheet;
            _options = options;
            _propertyInfoList = propertyInfoList;
            _dataColumnList = dataColumnList;

            //when there is no header row, data must start at row 1 (the reader expects it there in NoHeader mode)
            _excelRow = options.CreateHeaderRow ? 1 : 0;

            Name = name;

            CreateTypeFormatMap(options);
            CreateHyperLinkNamedStyle();
        }

        private void CreateTypeFormatMap(ExcelWriterOptions options)
        {
            _typeFormatMap = ExcelWriterHelper.TypeFormatMap.MergeRight(options.TypeFormatMap ?? []);
            if (options.FormatIntegerValues)
            {
                _typeFormatMap[typeof(int)] = "###,###,###,###";
                _typeFormatMap[typeof(short)] = "###,###,###,###";
            }
        }

        public void WriteRow<T>(T row)
        {
            ExcelCell[] cells = ExcelWriterHelper.CreateExcelCellRow(_propertyInfoList, row);
            WriteRow(cells);
        }

        public void WriteRow(DataRow row)
        {
            ExcelCell[] cells = ExcelWriterHelper.CreateExcelCellRow(_dataColumnList, row);
            WriteRow(cells);
        }

        internal void WriteRow(ExcelCell[] row)
        {
            _excelRow += 1;
            _excelColumn = 0;

            foreach (ExcelCell cell in row)
            {
                using ExcelRange excelCell = _worksheet.Cells[_excelRow, ++_excelColumn];

                object? value = cell.Value;
                Type valueType = value?.GetType() ?? _nullType;

                excelCell.Value = value;

                if (_typeFormatMap.TryGetValue(valueType, out string format))
                {
                    excelCell.Style.Numberformat.Format = format;
                }
                else if (valueType == typeof(string)
                    && Uri.TryCreate(value?.ToString(), UriKind.Absolute, out Uri uri)
                    && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
                {
                    string uriString = uri.ToString();
                    excelCell.Value = uriString;
                    excelCell.Hyperlink = new ExcelHyperLink(uriString, UriKind.Absolute)
                    {
                        Display = uriString
                    };
                    excelCell.StyleName = HyperLinkNamedStyle;
                }
            }
        }

        public void Save()
        {
            ExcelWriterHelper.AutoFitColumns(_worksheet);
            ExcelWriterHelper.ColorRows(_worksheet, _options);
        }

        private void CreateHyperLinkNamedStyle()
        {
            ExcelNamedStyleXml namedStyle = _worksheet.Workbook.Styles.CreateNamedStyle(HyperLinkNamedStyle);
            namedStyle.Style.Font.UnderLine = true;
            namedStyle.Style.Font.Color.SetColor(Color.Blue);
        }
    }
}
