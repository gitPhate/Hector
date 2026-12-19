using System.Data;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Hector.Excel
{
    public class ExcelWriter(ExcelWriterOptions options)
    {
        private readonly ExcelWriterOptions _options = options;

        public async Task CreateExcelFileAsync<T>(string sheetName, T[] data, Stream stream, string[]? propertiesToExclude = null)
        {
            using ExcelFile excelFile = new(stream, _options);
            ExcelSheet sheet = excelFile.CreateExcelSheet<T>(sheetName, propertiesToExclude);
            foreach (ExcelCell[] rows in ExcelWriterHelper.CreateExcelCellMatrix(data, propertiesToExclude))
            {
                sheet.WriteRow(rows);
            }
            sheet.Save();
            await excelFile.SaveAsync().ConfigureAwait(false);
        }

        public async Task CreateExcelFileAsync(string sheetName, DataTable data, Stream stream, string[]? propertiesToExclude = null)
        {
            using ExcelFile excelFile = new(stream, _options);
            DataColumn[] dataColumns = data.Columns.Cast<DataColumn>().ToArray();
            ExcelSheet sheet = excelFile.CreateExcelSheet(sheetName, dataColumns, propertiesToExclude);
            foreach (ExcelCell[] rows in ExcelWriterHelper.CreateExcelCellMatrix(data, propertiesToExclude))
            {
                sheet.WriteRow(rows);
            }
            sheet.Save();
            await excelFile.SaveAsync().ConfigureAwait(false);
        }

        public ExcelFile Open(Stream stream) => new(stream, _options);
    }
}