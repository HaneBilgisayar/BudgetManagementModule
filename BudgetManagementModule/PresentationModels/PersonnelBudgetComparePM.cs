using System;
using System.Data;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using ClosedXML.Excel;
using DevExpress.Utils;
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>
    /// Personel bütçe karşılaştırması. Satır projedir. Her ay bütçe, fiili ve fark kolonudur.
    /// </summary>
    public class PersonnelBudgetComparePM : BudgetPMBase
    {
        const string GridName = "gridPersonnelCompare";

        PersonnelBudgetCompareService.Page _page = new PersonnelBudgetCompareService.Page();
        bool _ready;

        string _modeText;
        public string ModeText
        {
            get { return _modeText; }
            set { _modeText = value; OnPropertyChanged(nameof(ModeText)); }
        }

        string _statusText;
        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        public PersonnelBudgetComparePM(IContainerExtension container)
            : base(container)
        {
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3766, "PersonnelCompareRefreshCommand", Text("Yenile"), p => Load(), null);
            CmdList.AddCmd(3767, "PersonnelCompareExcelCommand", Text("Excel'e aktar"), p => Export(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = Text(PersonnelBudgetCompareService.Menu);
            _ready = true;
            Load();
        }

        protected override void OnYearChanged()
        {
            if (_ready)
                Load();
        }

        void Load()
        {
            try
            {
                _page = PersonnelBudgetCompareService.Load(Year);
                int count = 0;
                foreach (PersonnelBudgetCompareService.Line line in _page.Lines)
                {
                    if (!line.Total)
                        count++;
                }
                ModeText = Text(_page.ByProject ? "Proje Bazında" : "Departman Bazında");
                StatusText = count == 0
                    ? Text("Bu yıl için kişi sayısı yok.")
                    : string.Format(Text("{0} proje. Fark, fiili eksi bütçedir."), count)
                        + (_page.ByProject ? "" : " " + Text("Departman kişi sayıları projelerine toplanır."));
            }
            catch (Exception ex)
            {
                _page = new PersonnelBudgetCompareService.Page();
                StatusText = ReadFailure(ex);
            }
            Bind();
        }

        void Bind()
        {
            LiveGridControl grid = FCtrl<LiveGridControl>(GridName);
            if (grid == null)
                return;
            DataTable table = Table(_page);
            grid.BeginDataUpdate();
            try
            {
                grid.AutoGenerateColumns = AutoGenerateColumnsMode.None;
                grid.ItemsSource = null;
                grid.Columns.Clear();
                if (grid.View is TableView view)
                {
                    view.AllowEditing = false;
                    view.ShowGroupPanel = false;
                    view.NavigationStyle = GridViewNavigationStyle.Row;
                    view.AutoWidth = false;
                    view.AllowSorting = false;
                }
                AddText(grid, "Code", Text("Kod"), 90, true);
                AddText(grid, "Name", Text("Proje"), 200, true);
                for (int month = 1; month <= 12; month++)
                {
                    string caption = BudgetManagementConsts.MonthName(month);
                    AddNumber(grid, Budget(month), caption + " " + Text("Bütçe"));
                    AddNumber(grid, Actual(month), caption + " " + Text("Fiili"));
                    AddNumber(grid, Diff(month), caption + " " + Text("Fark"));
                }
                AddNumber(grid, "BudgetTotal", Text("Toplam Bütçe"));
                AddNumber(grid, "ActualTotal", Text("Toplam Fiili"));
                AddNumber(grid, "DiffTotal", Text("Toplam Fark"));
                grid.ItemsSource = table.DefaultView;
            }
            finally
            {
                grid.EndDataUpdate();
            }
        }

        static void AddText(LiveGridControl grid, string field, string caption, double width, bool frozen)
        {
            grid.Columns.Add(new GridColumn
            {
                FieldName = field,
                Header = caption,
                Width = new GridColumnWidth(width),
                Fixed = frozen ? FixedStyle.Left : FixedStyle.None,
                AllowSorting = DefaultBoolean.False,
                ReadOnly = true,
                CellStyle = CellStyle(false)
            });
        }

        static void AddNumber(LiveGridControl grid, string field, string caption)
        {
            grid.Columns.Add(new GridColumn
            {
                FieldName = field,
                Header = caption,
                Width = new GridColumnWidth(88),
                AllowSorting = DefaultBoolean.False,
                ReadOnly = true,
                CellStyle = CellStyle(true)
            });
        }

        static Style CellStyle(bool number)
        {
            Style style = new Style(typeof(LightweightCellEditor));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, number ? HorizontalAlignment.Right : HorizontalAlignment.Left));
            DataTrigger total = new DataTrigger { Binding = new Binding("RowData.Row.Look"), Value = "Total" };
            SolidColorBrush back = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#DBEAFE"));
            back.Freeze();
            total.Setters.Add(new Setter(Control.BackgroundProperty, back));
            total.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.Bold));
            style.Triggers.Add(total);
            return style;
        }

        static DataTable Table(PersonnelBudgetCompareService.Page page)
        {
            DataTable table = new DataTable("PersonnelBudgetCompare");
            table.Columns.Add("Look", typeof(string));
            table.Columns.Add("Code", typeof(string));
            table.Columns.Add("Name", typeof(string));
            for (int month = 1; month <= 12; month++)
            {
                table.Columns.Add(Budget(month), typeof(int));
                table.Columns.Add(Actual(month), typeof(int));
                table.Columns.Add(Diff(month), typeof(int));
            }
            table.Columns.Add("BudgetTotal", typeof(int));
            table.Columns.Add("ActualTotal", typeof(int));
            table.Columns.Add("DiffTotal", typeof(int));
            if (page == null)
                return table;
            foreach (PersonnelBudgetCompareService.Line line in page.Lines)
            {
                DataRow row = table.NewRow();
                row["Look"] = line.Total ? "Total" : "";
                row["Code"] = line.Code;
                row["Name"] = line.Name;
                int budgetTotal = 0;
                int actualTotal = 0;
                for (int month = 1; month <= 12; month++)
                {
                    int budget = line.Budget[month];
                    int actual = line.Actual[month];
                    row[Budget(month)] = budget;
                    row[Actual(month)] = actual;
                    row[Diff(month)] = actual - budget;
                    budgetTotal += budget;
                    actualTotal += actual;
                }
                row["BudgetTotal"] = budgetTotal;
                row["ActualTotal"] = actualTotal;
                row["DiffTotal"] = actualTotal - budgetTotal;
                table.Rows.Add(row);
            }
            return table;
        }

        static string Budget(int month)
        {
            return "B" + month.ToString("00", CultureInfo.InvariantCulture);
        }

        static string Actual(int month)
        {
            return "F" + month.ToString("00", CultureInfo.InvariantCulture);
        }

        static string Diff(int month)
        {
            return "D" + month.ToString("00", CultureInfo.InvariantCulture);
        }

        void Export()
        {
            if (_page == null || _page.Lines.Count == 0)
            {
                Warn(Text("Aktarılacak satır yok."));
                return;
            }
            try
            {
                DataTable table = Table(_page);
                using (XLWorkbook book = new XLWorkbook())
                {
                    IXLWorksheet sheet = book.Worksheets.Add("Karsilastirma");
                    sheet.Cell(1, 1).Value = BudgetTitle.Words(Text(PersonnelBudgetCompareService.Menu) + " " + Year.ToString(CultureInfo.InvariantCulture));
                    sheet.Cell(1, 1).Style.Font.Bold = true;
                    int column = 1;
                    ExcelWrite.Header(sheet.Cell(2, column++), Text("Kod"));
                    ExcelWrite.Header(sheet.Cell(2, column++), Text("Proje"));
                    for (int month = 1; month <= 12; month++)
                    {
                        string caption = BudgetManagementConsts.MonthName(month);
                        ExcelWrite.Header(sheet.Cell(2, column++), caption + " " + Text("Bütçe"));
                        ExcelWrite.Header(sheet.Cell(2, column++), caption + " " + Text("Fiili"));
                        ExcelWrite.Header(sheet.Cell(2, column++), caption + " " + Text("Fark"));
                    }
                    ExcelWrite.Header(sheet.Cell(2, column++), Text("Toplam Bütçe"));
                    ExcelWrite.Header(sheet.Cell(2, column++), Text("Toplam Fiili"));
                    ExcelWrite.Header(sheet.Cell(2, column), Text("Toplam Fark"));
                    int rowNo = 3;
                    foreach (DataRow row in table.Rows)
                    {
                        bool total = BudgetDb.Str(row["Look"]) == "Total";
                        int cell = 1;
                        WriteText(sheet.Cell(rowNo, cell++), BudgetDb.Str(row["Code"]), total);
                        WriteText(sheet.Cell(rowNo, cell++), BudgetDb.Str(row["Name"]), total);
                        for (int month = 1; month <= 12; month++)
                        {
                            WriteNumber(sheet.Cell(rowNo, cell++), BudgetDb.Int(row[Budget(month)]), total);
                            WriteNumber(sheet.Cell(rowNo, cell++), BudgetDb.Int(row[Actual(month)]), total);
                            WriteNumber(sheet.Cell(rowNo, cell++), BudgetDb.Int(row[Diff(month)]), total);
                        }
                        WriteNumber(sheet.Cell(rowNo, cell++), BudgetDb.Int(row["BudgetTotal"]), total);
                        WriteNumber(sheet.Cell(rowNo, cell++), BudgetDb.Int(row["ActualTotal"]), total);
                        WriteNumber(sheet.Cell(rowNo, cell), BudgetDb.Int(row["DiffTotal"]), total);
                        rowNo++;
                    }
                    sheet.SheetView.FreezeRows(2);
                    sheet.SheetView.FreezeColumns(2);
                    sheet.Columns().AdjustToContents();
                    ExcelWrite.Open(book, PersonnelBudgetCompareService.Menu + " " + Year.ToString(CultureInfo.InvariantCulture));
                }
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
            }
        }

        static void WriteText(IXLCell cell, string value, bool total)
        {
            cell.Value = value ?? string.Empty;
            Paint(cell, total);
        }

        static void WriteNumber(IXLCell cell, int value, bool total)
        {
            cell.Value = value;
            cell.Style.NumberFormat.Format = "#,##0";
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
            Paint(cell, total);
        }

        static void Paint(IXLCell cell, bool total)
        {
            if (!total)
                return;
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#DBEAFE");
        }
    }
}
