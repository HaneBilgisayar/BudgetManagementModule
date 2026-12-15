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
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Gelir bütçe karşılaştırması. Yıl değişince yeniden okunur. Bütçe fişi yazılmaz.</summary>
    public sealed class RevenueBudgetComparePM : BudgetPMBase
    {
        const string GridName = "gridRevenueBudgetCompare";
        RevenueBudgetCompareEngine.Page _page = new RevenueBudgetCompareEngine.Page();
        bool _ready;

        public string Banner { get; private set; } = RevenueBudgetCompareEngine.Menu;
        public string InfoText { get; private set; } = "";
        public string StatusText { get; private set; } = "";
        public bool OptionsExpanded { get; private set; } = true;

        public RevenueBudgetComparePM(IContainerExtension container)
            : base(container)
        {
        }

        public override void Init()
        {
            base.Init();
            YearList.Clear();
            int max = BudgetSettings.YearHigh(1);
            for (int year = max; year >= BudgetSettings.YearLow(2015); year--)
                YearList.Add(year);
            Year = BudgetSettings.WorkingYear;
            PmTitle = Text(RevenueBudgetCompareEngine.Menu);
            Banner = BudgetTitle.Words(RevenueBudgetCompareEngine.Menu + " " + Year.ToString(CultureInfo.InvariantCulture));
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3881, "RevenueBudgetCompareRefreshCommand", Text("Yenile"), p => Load(), null);
            CmdList.AddCmd(3882, "RevenueBudgetCompareHelpCommand", Text("Açıklama"), p => ShowHelp(), null);
            CmdList.AddCmd(3883, "RevenueBudgetCompareExcelCommand", Text("Excel'e aktar"), p => ExportExcel(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            LiveLayoutPanel options = FCtrl("WorkListOptionsPanel") as LiveLayoutPanel;
            if (options != null)
            {
                options.Visibility = Visibility.Visible;
                OptionsExpanded = true;
                OnPropertyChanged(nameof(OptionsExpanded));
            }
            _ready = true;
            Load();
        }

        protected override void OnYearChanged()
        {
            Banner = BudgetTitle.Words(RevenueBudgetCompareEngine.Menu + " " + Year.ToString(CultureInfo.InvariantCulture));
            OnPropertyChanged(nameof(Banner));
            if (_ready)
                Load();
        }

        void Load()
        {
            if (!PrepareActuals())
            {
                _page = new RevenueBudgetCompareEngine.Page { Columns = RevenueBudgetCompareEngine.Columns() };
                InfoText = Text(ActualSnapshot.EmptyText);
                StatusText = InfoText;
                OnPropertyChanged(nameof(InfoText));
                OnPropertyChanged(nameof(StatusText));
                Bind();
                return;
            }
            try
            {
                _page = RevenueBudgetCompareEngine.Load(BudgetDb.CompanyId, Year);
                InfoText = _page.Note ?? "";
                StatusText = _page.Lines.Count.ToString(CultureInfo.InvariantCulture) + " satır";
            }
            catch (Exception ex)
            {
                _page = new RevenueBudgetCompareEngine.Page { Columns = RevenueBudgetCompareEngine.Columns() };
                InfoText = ex.Message;
                StatusText = ex.Message;
            }
            OnPropertyChanged(nameof(InfoText));
            OnPropertyChanged(nameof(StatusText));
            Bind();
        }

        void Bind()
        {
            GridControl grid = FCtrl<GridControl>(GridName);
            if (grid == null)
                return;
            DataTable table = Table(_page);
            grid.BeginDataUpdate();
            try
            {
                grid.ItemsSource = null;
                grid.Columns.Clear();
                if (grid.View is TableView view)
                {
                    view.ShowGroupPanel = false;
                    view.NavigationStyle = GridViewNavigationStyle.Row;
                    view.AutoWidth = false;
                }
                foreach (RevenueBudgetCompareEngine.Column column in _page.Columns)
                {
                    grid.Columns.Add(new GridColumn
                    {
                        FieldName = column.Field,
                        Header = column.Caption,
                        Width = new GridColumnWidth(column.Width),
                        Fixed = column.Frozen ? FixedStyle.Left : FixedStyle.None,
                        AllowSorting = DevExpress.Utils.DefaultBoolean.False,
                        AllowColumnFiltering = DevExpress.Utils.DefaultBoolean.False,
                        ReadOnly = true,
                        CellStyle = CellStyle(column.Amount)
                    });
                }
                BudgetGridMenu.Bind(grid, table.DefaultView);
            }
            finally
            {
                grid.EndDataUpdate();
            }
        }

        static DataTable Table(RevenueBudgetCompareEngine.Page page)
        {
            DataTable table = new DataTable();
            table.Columns.Add("Look");
            if (page != null && page.Columns != null)
            {
                foreach (RevenueBudgetCompareEngine.Column column in page.Columns)
                {
                    if (!table.Columns.Contains(column.Field))
                        table.Columns.Add(column.Field);
                }
            }
            if (page == null || page.Lines == null)
                return table;
            foreach (RevenueBudgetCompareEngine.Line line in page.Lines)
            {
                DataRow row = table.NewRow();
                row["Look"] = line.Look ?? "";
                foreach (RevenueBudgetCompareEngine.Column column in page.Columns)
                {
                    if (column.Field == "Sira")
                        row[column.Field] = line.Sira.ToString(CultureInfo.InvariantCulture);
                    else if (column.Field == "Group")
                        row[column.Field] = line.Group ?? "";
                    else if (column.Field == "Code")
                        row[column.Field] = line.Code ?? "";
                    else if (column.Field == "Moving")
                        row[column.Field] = line.Moving ?? "";
                    else if (column.Field == "Name")
                        row[column.Field] = line.Name ?? "";
                    else if (column.CellIndex >= 0)
                        row[column.Field] = line.Cells != null && column.CellIndex < line.Cells.Length ? (line.Cells[column.CellIndex] ?? "") : "";
                }
                table.Rows.Add(row);
            }
            return table;
        }

        static Style CellStyle(bool amount)
        {
            Style style = new Style(typeof(LightweightCellEditor));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.White));
            style.Setters.Add(new Setter(Control.ForegroundProperty, Brushes.Black));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, amount ? HorizontalAlignment.Right : HorizontalAlignment.Left));
            Look(style, "Tonaj", "#CCFBF1", "#111827", FontWeights.Bold);
            Look(style, "Detail", "#FDE68A", "#111827", FontWeights.SemiBold);
            Look(style, "Total", "#DBEAFE", "#111827", FontWeights.Bold);
            return style;
        }

        static void Look(Style style, string key, string back, string fore, FontWeight weight)
        {
            DataTrigger trigger = new DataTrigger
            {
                Binding = new Binding("RowData.Row.Look"),
                Value = key
            };
            trigger.Setters.Add(new Setter(Control.BackgroundProperty, BrushOf(back)));
            trigger.Setters.Add(new Setter(Control.ForegroundProperty, BrushOf(fore)));
            trigger.Setters.Add(new Setter(Control.FontWeightProperty, weight));
            style.Triggers.Add(trigger);
        }

        static SolidColorBrush BrushOf(string hex)
        {
            SolidColorBrush brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }

        void ExportExcel()
        {
            if (_page == null || _page.Lines == null || _page.Lines.Count == 0 || _page.Columns == null || _page.Columns.Count == 0)
            {
                Warn(Text("Aktarılacak satır yok."));
                return;
            }
            try
            {
                using (XLWorkbook book = new XLWorkbook())
                {
                    IXLWorksheet ws = book.Worksheets.Add("Rapor");
                    int count = _page.Columns.Count;
                    if (count > 1)
                        ws.Range(1, 1, 1, count).Merge();
                    IXLCell title = ws.Cell(1, 1);
                    title.Value = Banner;
                    title.Style.Font.Bold = true;
                    title.Style.Font.FontSize = 16;
                    title.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
                    int headerRow = 2;
                    for (int c = 0; c < count; c++)
                        ExcelWrite.Header(ws.Cell(headerRow, c + 1), _page.Columns[c].Caption);
                    int rowNo = headerRow + 1;
                    foreach (RevenueBudgetCompareEngine.Line line in _page.Lines)
                    {
                        string fill = FillOf(line.Look);
                        for (int c = 0; c < count; c++)
                        {
                            RevenueBudgetCompareEngine.Column column = _page.Columns[c];
                            IXLCell cell = ws.Cell(rowNo, c + 1);
                            if (column.Amount)
                                ExcelWrite.DisplayNumber(cell, TextOf(line, column));
                            else
                                ExcelWrite.Cell(cell, TextOf(line, column), ExcelNumberKind.Text);
                            if (!string.IsNullOrEmpty(fill) && fill != "#FFFFFF")
                                cell.Style.Fill.BackgroundColor = XLColor.FromHtml(fill);
                            if (line.Look == "Tonaj" || line.Look == "Total")
                                cell.Style.Font.Bold = true;
                        }
                        rowNo++;
                    }
                    ws.SheetView.FreezeRows(headerRow);
                    ws.Columns().AdjustToContents();
                    ExcelWrite.Open(book, string.IsNullOrWhiteSpace(Banner) ? RevenueBudgetCompareEngine.Menu : Banner);
                }
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
            }
        }

        static string TextOf(RevenueBudgetCompareEngine.Line line, RevenueBudgetCompareEngine.Column column)
        {
            if (column.Field == "Sira")
                return line.Sira.ToString(CultureInfo.InvariantCulture);
            if (column.Field == "Group")
                return line.Group ?? "";
            if (column.Field == "Code")
                return line.Code ?? "";
            if (column.Field == "Moving")
                return line.Moving ?? "";
            if (column.Field == "Name")
                return line.Name ?? "";
            if (column.CellIndex >= 0 && line.Cells != null && column.CellIndex < line.Cells.Length)
                return line.Cells[column.CellIndex] ?? "";
            return "";
        }

        static string FillOf(string look)
        {
            if (look == "Tonaj")
                return "#CCFBF1";
            if (look == "Detail")
                return "#FDE68A";
            if (look == "Total")
                return "#DBEAFE";
            return "#FFFFFF";
        }

        void ShowHelp()
        {
            TextBlock text = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(16),
                FontSize = 14,
                Text =
                    (string.IsNullOrWhiteSpace(InfoText) ? "" : InfoText.Trim() + "\r\n\r\n") +
                    "Gelir bütçe karşılaştırması nasıl okunur\r\n\r\n" +
                    "Açılınca seçili yılın 6’lı geliri, satış bütçesi ve tonajı okunur. İlk satır Bütçe Yıkama KG / Fiili Yıkama KG’dir ve tutar toplamına girmez. Her ay dört kolondur: Bütçe, Gelir, Fark ve Oran. Toplam da aynı dörtlüdür. Ekrandaki tutarlar kaydedilmiş bir bütçe fişi değildir. Bütçe fişi yazılmaz.\r\n\r\n" +
                    "Yıkama KG. Bütçe kolonu onaylı satış bütçesinin miktarıdır. Cari satırı olan hizmette cari miktarı alınır. Cari satır yoksa cari boş satırın miktarı alınır. Gelir kolonu fiili tonajdır: temiz satış kilosu. Sözleşme bedelsizinde bedelsiz kilo düşer.\r\n\r\n" +
                    "Karşılaştırma. Bütçe, seçilen yılın plan tutarıdır. Gelir, aynı yılın onaylı muhasebe fişinde o hesabın ay tutarıdır; alacak eksi borçtur. Fark, gelir eksi bütçedir. Oran, farkın bütçeye bölümüdür. Bütçe sıfırsa oran çizgidir. Sarı satır ana hesaptır. Beyaz satır alt hesaptır. Mavi satır toplamdır.\r\n\r\n" +
                    "Eksik aylar. Önce aynı yılın 6’lı satış bütçesine bakılır. O toplam sıfırsa 740 hesabının aylık bütçesi kullanılır. 600’de fiili olan ay olduğu gibi kalır. Fiili olmayan ay, o ayın bütçesi çarpı orandır. 601’in planı sıfırdır. 602, hareketli ayların ortalamasıdır. 610 ve 611, olgun aydaki oranın plan satışa gider olarak yazılmasıdır. 622 ve 631, 600 ile olan ilişkidir. 632, hareketli ayların ortalamasıdır. 642, son üç dolu ayın ortalamasıdır. 661 yalnız 661 03 01 01’dir. 679 yalnız 679 03 01 01’dir. 689, 689 03 01 01, 689 03 01 06 ve 689 03 01 10 hariçtir.\r\n\r\n" +
                    "Yıl toplamı kârsa Aralık ayına yüzde 25 vergi karşılığı eksi yazılır. Zarar yılında vergi sıfırdır."
            };
            Window window = new Window
            {
                Title = RevenueBudgetCompareEngine.Menu,
                Width = 760,
                Height = 560,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = new ScrollViewer { Content = text }
            };
            window.ShowDialog();
        }
    }
}
