using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using LiveCore.Desktop.UI.Controls;
using ClosedXML.Excel;
using DevExpress.Xpf.Editors.Settings;
using DevExpress.Xpf.Grid;
using Prism.Ioc;
using Sentez.BudgetManagementModule;
using Sentez.Common.Commands;
using Sentez.Common.SystemServices;
using Sentez.Common.ModuleBase;
using Sentez.Common.PresentationModels;
using Sentez.Data.BusinessObjects;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Gider bütçesi. Dört alt rapor aynı okumayı kullanır.</summary>

    public sealed partial class ExpenseBudgetReviewPM : BudgetPMBase
    {
        void Export(bool preview)
        {
            if (_facts == null || _tabs.Count == 0)
            {
                Warn(Text("Aktarılacak veri yok. Yenile'ye basın."));
                return;
            }
            string path = ExcelWrite.Prepare(FileName());
            try
            {
                using (XLWorkbook book = new XLWorkbook())
                {
                    if (preview)
                    {
                        HashSet<string> one = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        IXLWorksheet ws = book.Worksheets.Add(SheetName(_selected?.Header, one));
                        WriteSheet(ws, _page, _columns);
                    }
                    else
                    {
                        ExpenseBudgetReviewEngine.Options options = CurrentOptions();
                        HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (ExpenseBudgetReviewEngine.Tab tab in _tabs)
                        {
                            ExpenseBudgetReviewEngine.Page page = ExpenseBudgetReviewEngine.Build(_facts, options, tab);
                            bool detail = _shape == ExpenseBudgetReviewEngine.ShapeProject && tab != null && !tab.IsTotal;
                            IXLWorksheet ws = book.Worksheets.Add(SheetName(tab.Header, used));
                            WriteSheet(ws, page, Columns(detail));
                        }
                    }
                    SaveWorkbook(book, ref path);
                }
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
                return;
            }
            if (File.Exists(path))
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }

        void WriteSheet(IXLWorksheet ws, ExpenseBudgetReviewEngine.Page page, List<Col> columns)
        {
            ws.Cell(1, 1).Value = Banner;
            ws.Cell(1, 1).Style.Font.Bold = true;
            for (int c = 0; c < columns.Count; c++)
            {
                IXLCell cell = ws.Cell(3, c + 1);
                cell.Value = columns[c].Caption;
                cell.Style.Font.Bold = true;
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml(columns[c].Back);
            }
            int rowNo = WriteRows(ws, page?.Body, 4, columns);
            WriteRows(ws, page?.Foot, rowNo, columns);
            ws.SheetView.FreezeRows(3);
            ws.Columns().AdjustToContents();
        }

        static void SaveWorkbook(XLWorkbook book, ref string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
                ReportStamp.Save(book, path);
            }
            catch (IOException)
            {
                string folder = Path.GetDirectoryName(path) ?? Path.GetTempPath();
                string name = Path.GetFileNameWithoutExtension(path);
                path = Path.Combine(folder, name + " " + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".xlsx");
                ReportStamp.Save(book, path);
            }
        }

        int WriteRows(IXLWorksheet ws, DataTable table, int rowNo, List<Col> columns)
        {
            if (table == null)
                return rowNo;
            foreach (DataRow dataRow in table.Rows)
            {
                for (int c = 0; c < columns.Count; c++)
                {
                    Col column = columns[c];
                    IXLCell cell = ws.Cell(rowNo, c + 1);
                    object value = dataRow.Table.Columns.Contains(column.Field) ? dataRow[column.Field] : null;
                    if (column.Amount)
                    {
                        cell.Style.NumberFormat.Format = "#,##0.00";
                        if (value != null && value != DBNull.Value)
                            cell.Value = Convert.ToDecimal(value);
                    }
                    else if (ExcelCells.DiffField(column.Field))
                        ExcelCells.WriteMoney(cell, value);
                    else if (ExcelCells.RateField(column.Field))
                        ExcelCells.WritePercent(cell, value);
                    else if (value != null && value != DBNull.Value)
                        cell.Value = Convert.ToString(value);
                }
                Paint(ws.Range(rowNo, 1, rowNo, columns.Count), Convert.ToString(dataRow["Look"]), SectionOf(dataRow));
                rowNo++;
            }
            return rowNo;
        }

        static string SectionOf(DataRow row)
        {
            return row != null && row.Table.Columns.Contains("Section") ? Convert.ToString(row["Section"]) : string.Empty;
        }

        static void Paint(IXLRange range, string look, string section)
        {
            string back = null;
            string fore = null;
            bool bold = false;
            bool italic = false;
            switch (look)
            {
                case "Over": back = "#FECACA"; break;
                case "Under": back = "#BBF7D0"; break;
                case "Unbudgeted": back = "#FDE68A"; break;
                case "Zero": back = "#E2E8F0"; break;
                case "Actual": back = "#ECFDF5"; italic = true; break;
            }
            if (back == null)
                Fill(ReportSectionPaint.Color(section, BudgetDb.CompanyId), ref back, ref fore, ref bold);
            if (back == null)
                return;
            range.Style.Fill.BackgroundColor = XLColor.FromHtml(back);
            if (fore != null)
                range.Style.Font.FontColor = XLColor.FromHtml(fore);
            if (bold)
                range.Style.Font.Bold = true;
            if (italic)
                range.Style.Font.Italic = true;
        }

        static void Fill(ReportSectionPaint.Section section, ref string back, ref string fore, ref bool bold)
        {
            if (section == null)
                return;
            back = section.Back;
            fore = section.Fore;
            bold = section.Bold;
        }

        string FileName()
        {
            string name = string.IsNullOrWhiteSpace(PmTitle) ? "Gider Bütçe Raporu" : PmTitle.Trim();
            foreach (char bad in Path.GetInvalidFileNameChars())
                name = name.Replace(bad, ' ');
            return name.Trim() + ".xlsx";
        }

        static string SheetName(string header, HashSet<string> used)
        {
            string raw = string.IsNullOrWhiteSpace(header) ? "Sayfa" : header.Trim();
            foreach (char bad in new[] { '\\', '/', '*', '?', ':', '[', ']' })
                raw = raw.Replace(bad, ' ');
            if (raw.Length > 31)
                raw = raw.Substring(0, 31);
            string name = raw;
            int n = 2;
            while (!used.Add(name))
            {
                string suffix = " " + n++;
                name = (raw.Length + suffix.Length > 31 ? raw.Substring(0, 31 - suffix.Length) : raw) + suffix;
            }
            return name;
        }
    }
}
