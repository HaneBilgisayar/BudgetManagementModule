using System;
using System.Data;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using ClosedXML.Excel;
using DevExpress.Xpf.Core.ConditionalFormatting;
using DevExpress.Xpf.Grid;
using Prism.Ioc;
using Sentez.Localization;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Gelir Tablosu Aylık Bütçe. Ekran anahtarı geliraylik. Seçenek fişi yeniden okumaz.</summary>
    public sealed class MonthlyIncomeStatementPM : BudgetReportScreenPMBase
    {
        const string GridName = "gridMonthlyIncomeStatement";

        MonthlyIncomeStatementEngine.Source _source = new MonthlyIncomeStatementEngine.Source();
        MonthlyIncomeStatementEngine.Page _page = new MonthlyIncomeStatementEngine.Page();
        string _pageMode = "Tutar";

        MonthlyIncomeStatementPolicy Options => Policy as MonthlyIncomeStatementPolicy;
        protected override string YearOptionName => MonthlyIncomeStatementPolicy.YearOption;

        public string Banner { get; private set; } = BudgetTitle.Words(MonthlyIncomeStatementEngine.BannerTitle);

        string _statusText = "";
        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        public MonthlyIncomeStatementPM(IContainerExtension container) : base(container) { }

        public override void Init()
        {
            base.Init();
            PmTitle = Text(MonthlyIncomeStatementEngine.Menu);
            RefreshBanner();
            EnsurePolicy();
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(4001, "MonthlyIncomeStatementRefreshCommand", SLanguage.GetString("Yenile"), p => { MonthlyIncomeStatementEngine.Forget(BudgetDb.CompanyId, Year); LoadReport(); }, null);
            CmdList.AddCmd(4002, "MonthlyIncomeStatementExcelCommand", SLanguage.GetString("Excel'e aktar"), p => ExportExcel(), null);
            CmdList.AddCmd(4004, "MonthlyIncomeStatementHesapCommand", SLanguage.GetString("Hesaplama"), p => SetPage("Hesaplama"), null);
            CmdList.AddCmd(4005, "MonthlyIncomeStatementHelpCommand", SLanguage.GetString("Açıklama"), p => ShowHelp(), null);
        }

        protected override BudgetOptionPolicy CreatePolicy()
        {
            return new MonthlyIncomeStatementPolicy(_container);
        }

        void SetPage(string mode)
        {
            _pageMode = mode;
            PresentReport();
        }

        protected override void LoadReport()
        {
            RefreshBanner();
            if (!PrepareActuals())
            {
                _source = new MonthlyIncomeStatementEngine.Source { SideNote = Text(ActualSnapshot.EmptyText) };
                PresentReport();
                return;
            }
            try
            {
                _source = MonthlyIncomeStatementEngine.Load(BudgetDb.CompanyId, Year);
            }
            catch (Exception ex)
            {
                _source = new MonthlyIncomeStatementEngine.Source { SideNote = ReadFailure(ex) };
            }
            PresentReport();
        }

        protected override void PresentReport()
        {
            MonthlyIncomeStatementEngine.Options options = ReadOptions();
            options.Page = _pageMode;
            _page = MonthlyIncomeStatementEngine.Present(_source, options, Year);
            StatusText = _source == null || string.IsNullOrEmpty(_source.SideNote) ? "" : _source.SideNote;
            Bind();
        }

        MonthlyIncomeStatementEngine.Options ReadOptions()
        {
            MonthlyIncomeStatementEngine.Options options = new MonthlyIncomeStatementEngine.Options();
            if (Options == null)
                return options;
            options.Values = Options.ReadString(MonthlyIncomeStatementPolicy.ValuesOption, "Bütçe / Fiili");
            options.Period = Options.ReadString(MonthlyIncomeStatementPolicy.PeriodOption, "Aylık");
            options.Months = Options.ReadMonths();
            options.ShowIdle = Options.ReadInt(MonthlyIncomeStatementPolicy.IdleOption, 1) == 1;
            return options;
        }

        void Bind()
        {
            GridControl grid = FCtrl<GridControl>(GridName);
            if (grid == null || _page.Columns == null)
                return;
            DataTable table = new DataTable();
            table.Columns.Add("Look");
            foreach (MonthlyIncomeStatementEngine.Column column in _page.Columns)
            {
                if (!table.Columns.Contains(column.Field))
                    table.Columns.Add(column.Field);
            }
            foreach (MonthlyIncomeStatementEngine.Line line in _page.Lines)
            {
                DataRow row = table.NewRow();
                row["Look"] = line.Look ?? "";
                foreach (MonthlyIncomeStatementEngine.Column column in _page.Columns)
                    row[column.Field] = TextOf(line, column.Field);
                table.Rows.Add(row);
            }
            grid.BeginDataUpdate();
            try
            {
                grid.ItemsSource = null;
                grid.Columns.Clear();
                TableView view = grid.View as TableView;
                if (view != null)
                {
                    view.AllowEditing = false;
                    view.ShowGroupPanel = false;
                    view.NavigationStyle = GridViewNavigationStyle.Row;
                    view.AutoWidth = false;
                    PaintRows(view);
                }
                foreach (MonthlyIncomeStatementEngine.Column column in _page.Columns)
                {
                    grid.Columns.Add(new GridColumn
                    {
                        FieldName = column.Field,
                        Header = column.Caption,
                        Width = new GridColumnWidth(column.Width),
                        Fixed = column.Frozen ? FixedStyle.Left : FixedStyle.None,
                        AllowSorting = DevExpress.Utils.DefaultBoolean.False,
                        ReadOnly = true
                    });
                }
                grid.Columns.Add(new GridColumn { FieldName = "Look", Visible = false, ShowInColumnChooser = false });
                BudgetGridMenu.Bind(grid, table.DefaultView);
            }
            finally
            {
                grid.EndDataUpdate();
            }
        }

        static void WriteExcel(IXLCell cell, MonthlyIncomeStatementEngine.Line line, string field)
        {
            if (field == "Account" || field == "Item" || field == "Name" || field == "Field" || field == "Formula")
            {
                ExcelWrite.Cell(cell, TextOf(line, field), ExcelNumberKind.Text);
                return;
            }
            decimal? number = Raw(line, field);
            if (number == null)
                return;
            if (line.Format == "Rate")
                ExcelWrite.Cell(cell, number.Value * 100m, ExcelNumberKind.PercentPoints);
            else if (line.Format == "Qty")
                ExcelWrite.Cell(cell, number.Value, ExcelNumberKind.Quantity);
            else if (line.Format == "Kur")
            {
                cell.Style.NumberFormat.Format = "#,##0.00";
                cell.Value = number.Value;
            }
            else
                ExcelWrite.Cell(cell, number.Value, ExcelNumberKind.Money);
        }

        static decimal? Raw(MonthlyIncomeStatementEngine.Line line, string field)
        {
            if (field == "BT")
                return line.BudgetTotal;
            if (field == "FT")
                return line.ActualTotal;
            int month;
            if (field.Length > 1 && field[0] == 'B' && int.TryParse(field.Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out month) && month >= 1 && month <= 12)
                return line.Budget[month];
            if (field.Length > 1 && field[0] == 'F' && int.TryParse(field.Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out month) && month >= 1 && month <= 12)
                return line.Actual[month];
            return null;
        }

        static string TextOf(MonthlyIncomeStatementEngine.Line line, string field)
        {
            if (field == "Account")
                return line.Account ?? "";
            if (field == "Item")
                return line.Item ?? "";
            if (field == "Name")
                return line.Name ?? "";
            if (field == "Field")
                return line.Field ?? "";
            if (field == "Formula")
                return line.Formula ?? "";
            if (field == "BT")
                return MonthlyIncomeStatementEngine.Show(line, line.BudgetTotal);
            if (field == "FT")
                return MonthlyIncomeStatementEngine.Show(line, line.ActualTotal);
            if (field.Length > 1 && field[0] == 'B' && int.TryParse(field.Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int budgetMonth))
                return MonthlyIncomeStatementEngine.Show(line, line.Budget[budgetMonth]);
            if (field.Length > 1 && field[0] == 'F' && int.TryParse(field.Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int actualMonth))
                return MonthlyIncomeStatementEngine.Show(line, line.Actual[actualMonth]);
            return "";
        }

        static void PaintRows(TableView view)
        {
            view.FormatConditions.Clear();
            Paint(view, "Tonaj", "#FDE68A", "#000000", false);
            Paint(view, "Kur", "#FEF3C7", "#000000", false);
            Paint(view, "Group", "#BFDBFE", "#000000", true);
            Paint(view, "Total", "#93C5FD", "#000000", true);
            Paint(view, "Ratio", "#DBEAFE", "#000000", true);
            Paint(view, "Kg", "#BAE6FD", "#000000", true);
            Paint(view, "Fx", "#7DD3FC", "#000000", true);
            Paint(view, "Detail", "#EFF6FF", "#000000", false);
        }

        static void Paint(TableView view, string look, string back, string fore, bool bold)
        {
            view.FormatConditions.Add(new FormatCondition
            {
                ApplyToRow = true,
                FieldName = "Look",
                ValueRule = ConditionRule.Equal,
                Value1 = look,
                Format = new Format
                {
                    Background = Brush(back),
                    Foreground = Brush(fore),
                    FontWeight = bold ? FontWeights.Bold : FontWeights.Normal
                }
            });
        }

        static SolidColorBrush Brush(string hex)
        {
            SolidColorBrush brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }

        protected override void RefreshBanner()
        {
            Banner = BudgetTitle.Words(MonthlyIncomeStatementEngine.BannerTitle + " " + Year.ToString(CultureInfo.InvariantCulture));
            OnPropertyChanged(nameof(Banner));
        }

        void ShowHelp()
        {
            string note = _page == null ? "" : (_page.Info ?? "");
            string text = (string.IsNullOrWhiteSpace(note) ? "" : note.Trim() + "\r\n\r\n")
                + "Gelir Tablosu Aylık Bütçe\r\n\r\n"
                + "Üstte Aylık Yıkama KG ve KUR durur. Katalog satırları A’dan EBITDAR’a kadar aynı sıradadır. Altta yedi fiyat satırı vardır.\r\n\r\n"
                + "BRÜT GELİR KG, (A + H + L) / Yıkama KG. SATIŞ FİYAT KG, bu paydan H9 düşülmüş halidir. NET GELİR KG, satış payından B1 ve B2’nin mutlak tutarını düşer. DÖVİZ GELİR, satış fiyat kg değerinin EUR kuruna bölümüdür.\r\n\r\n"
                + "KG BAŞINA GENEL MALİYET, indirim, maliyet, faaliyet, diğer gider, finansman, kur farkı ve amortismanın mutlak toplamının yıkama kg’ye bölümüdür. AMORTİSMAN HARİÇ KG MAL. amortismanı düşer. E BİTDA KG MALİYET amortisman, finansman ve kur farkını düşer.\r\n\r\n"
                + "Ay hücresi o ayın payını o ayın bölenine böler. Toplam, dönem payını dönem bölene böler. Oran, dönem payının dönem net satışına bölümüdür.";
            Window window = new Window
            {
                Title = MenuTitle(),
                Width = 760,
                Height = 520,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = new ScrollViewer
                {
                    Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16), FontSize = 14 }
                }
            };
            window.ShowDialog();
        }

        string MenuTitle()
        {
            return MonthlyIncomeStatementEngine.Menu + " " + Year.ToString(CultureInfo.InvariantCulture);
        }

        void ExportExcel()
        {
            if (_page.Lines == null || _page.Lines.Count == 0)
            {
                Warn(SLanguage.GetString("Aktarılacak satır yok."));
                return;
            }
            bool calc = _pageMode == "Hesaplama";
            string root = (calc ? "Gelir Tablosu Aylık Bütçe Hesaplama " : "Gelir Tablosu Aylık Bütçe ") + Year.ToString(CultureInfo.InvariantCulture);
            using (XLWorkbook book = new XLWorkbook())
            {
                IXLWorksheet ws = book.Worksheets.Add(calc ? "Hesaplama" : "Tutar");
                for (int c = 0; c < _page.Columns.Count; c++)
                {
                    IXLCell header = ws.Cell(1, c + 1);
                    header.Value = _page.Columns[c].Caption ?? "";
                    header.Style.Font.Bold = true;
                    header.Style.Font.FontColor = XLColor.White;
                    header.Style.Fill.BackgroundColor = XLColor.FromHtml("#1E40AF");
                }
                int rowNo = 2;
                foreach (MonthlyIncomeStatementEngine.Line line in _page.Lines)
                {
                    for (int c = 0; c < _page.Columns.Count; c++)
                        WriteExcel(ws.Cell(rowNo, c + 1), line, _page.Columns[c].Field);
                    IXLRange rowRange = ws.Range(rowNo, 1, rowNo, _page.Columns.Count);
                    rowRange.Style.Font.FontColor = XLColor.Black;
                    if (line.Look == "Total")
                        rowRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#93C5FD");
                    else if (line.Look == "Kg")
                        rowRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#BAE6FD");
                    else if (line.Look == "Fx")
                        rowRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#7DD3FC");
                    rowNo++;
                }
                ws.SheetView.FreezeRows(1);
                ws.Columns().AdjustToContents();
                ExcelWrite.Open(book, root);
            }
        }
    }
}
