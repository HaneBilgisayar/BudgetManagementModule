using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using ClosedXML.Excel;

namespace BudgetManagementModule.Services
{
    public sealed class TonnageExcelSheet
    {
        public string Name;
        public DataTable Table;
        public int SourceRows;
        public int SourceColumns;
        public int ShownRows;
        public int ShownColumns;
        public bool Truncated;
    }

    /// <summary>Tonaj Excel sayfasını ızgarada açar. Veritabanına yazmaz.</summary>
    public static class TonnageExcelGridReader
    {
        public const int MaxRows = 400;
        public const int MaxColumns = 16;

        public static IReadOnlyList<TonnageExcelSheet> Read(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                throw new InvalidOperationException("Dosya bulunamadı.");
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (XLWorkbook workbook = new XLWorkbook(stream))
            {
                if (workbook.Worksheets.Count == 0)
                    throw new InvalidOperationException("Excel sayfası yok.");
                List<TonnageExcelSheet> sheets = new List<TonnageExcelSheet>();
                foreach (IXLWorksheet sheet in workbook.Worksheets)
                    sheets.Add(ReadSheet(sheet));
                return sheets;
            }
        }

        static TonnageExcelSheet ReadSheet(IXLWorksheet sheet)
        {
            IXLRange used = sheet.RangeUsed();
            int sourceRows = used == null ? 0 : used.RowCount();
            int sourceColumns = used == null ? 0 : used.ColumnCount();
            int shownRows = Math.Min(sourceRows, MaxRows);
            int shownColumns = Math.Min(sourceColumns, MaxColumns);
            DataTable table = new DataTable(sheet.Name);
            table.Columns.Add("Satır", typeof(string));
            for (int c = 1; c <= shownColumns; c++)
                table.Columns.Add(ColumnName(c), typeof(string));

            if (used != null)
            {
                int firstRow = used.FirstRow().RowNumber();
                int firstColumn = used.FirstColumn().ColumnNumber();
                for (int r = 0; r < shownRows; r++)
                {
                    DataRow row = table.NewRow();
                    row["Satır"] = (firstRow + r).ToString(CultureInfo.InvariantCulture);
                    for (int c = 0; c < shownColumns; c++)
                        row[c + 1] = sheet.Cell(firstRow + r, firstColumn + c).GetFormattedString();
                    table.Rows.Add(row);
                }
            }

            return new TonnageExcelSheet
            {
                Name = sheet.Name,
                Table = table,
                SourceRows = sourceRows,
                SourceColumns = sourceColumns,
                ShownRows = shownRows,
                ShownColumns = shownColumns,
                Truncated = sourceRows > MaxRows || sourceColumns > MaxColumns
            };
        }

        static string ColumnName(int index)
        {
            return "C" + index.ToString(CultureInfo.InvariantCulture);
        }
    }
}
