using System;
using System.Collections;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using ClosedXML.Excel;
using DevExpress.Xpf.Grid;
using Prism.Ioc;
using Sentez.Common.Report;

namespace BudgetManagementModule.PresentationModels
{
    public sealed class MainGroupRevenuePM : BudgetReportScreenPMBase
    {
        const string GridName = "gridMainGroupRevenue";
        MainGroupRevenueEngine.Source _source = new MainGroupRevenueEngine.Source();
        MainGroupRevenueEngine.Page _page = new MainGroupRevenueEngine.Page();

        MainGroupRevenuePolicy Options => Policy as MainGroupRevenuePolicy;
        protected override string YearOptionName => MainGroupRevenuePolicy.YearOption;

        public string Banner { get; private set; } = MainGroupRevenueEngine.Menu;
        public string Band { get { return MainGroupRevenueEngine.Band; } }
        public string InfoText { get; private set; } = "";
        public string StatusText { get; private set; } = "";

        public MainGroupRevenuePM(IContainerExtension container) : base(container)
        {
        }

        public override void Init()
        {
            base.Init();
            Year = BudgetSettings.WorkingYear;
            PmTitle = Text(MainGroupRevenueEngine.Menu);
            RefreshBanner();
            EnsurePolicy();
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3921, "MainGroupRevenueRefreshCommand", Text("Yenile"), p => { MainGroupRevenueEngine.Forget(BudgetDb.CompanyId, Year); LoadReport(); }, null);
            CmdList.AddCmd(3922, "MainGroupRevenueHelpCommand", Text("Açıklama"), p => ShowHelp(), null);
            CmdList.AddCmd(3923, "MainGroupRevenueExcelCommand", Text("Excel'e aktar"), p => Preview(), null);
        }

        protected override void AfterViewLoaded()
        {
            ApplyAllMonths();
        }

        protected override BudgetOptionPolicy CreatePolicy()
        {
            return new MainGroupRevenuePolicy(_container);
        }

        string ValueMode()
        {
            string mode = Options == null
                ? MainGroupRevenueEngine.ValueActual
                : Options.ReadString(MainGroupRevenuePolicy.ValuesOption, MainGroupRevenueEngine.ValueActual);
            if (mode == MainGroupRevenueEngine.ValueBudget || mode == MainGroupRevenueEngine.ValueCompare)
                return mode;
            return MainGroupRevenueEngine.ValueActual;
        }

        protected override void RefreshBanner()
        {
            Banner = BudgetTitle.Words(Year.ToString(CultureInfo.InvariantCulture) + " " + MainGroupRevenueEngine.Menu + " · " + ValueMode());
            OnPropertyChanged(nameof(Banner));
        }

        protected override void LoadReport()
        {
            RefreshBanner();
            ActualSnapshot.ResetAsk();
            string prepareError = null;
            try
            {
                ActualSnapshot.Ensure(BudgetDb.CompanyId, Year);
            }
            catch (Exception ex)
            {
                prepareError = ReadFailure(ex);
            }
            try
            {
                _source = MainGroupRevenueEngine.Load(BudgetDb.CompanyId, Year);
            }
            catch (Exception ex)
            {
                _source = new MainGroupRevenueEngine.Source { Year = Year, Note = ReadFailure(ex) };
            }
            PresentReport();
            if (prepareError != null && (_source == null || string.IsNullOrEmpty(_source.Note)))
                StatusText = prepareError;
        }

        protected override void PresentReport()
        {
            RefreshBanner();
            string view = Options == null ? "Ana Grup" : Options.ReadString(MainGroupRevenuePolicy.ViewOption, "Ana Grup");
            string period = Options == null ? "Aylık" : Options.ReadString(MainGroupRevenuePolicy.PeriodOption, "Aylık");
            int[] months = Options == null ? Enumerable.Range(1, 12).ToArray() : Options.ReadMonths();
            _page = MainGroupRevenueEngine.Present(_source, view == "Detay Hesap", period, months, ValueMode());
            InfoText = _page.Note ?? "";
            StatusText = _source != null && !string.IsNullOrEmpty(_source.Note)
                ? _source.Note
                : _page.Lines.Count.ToString(CultureInfo.InvariantCulture) + " satır";
            OnPropertyChanged(nameof(InfoText));
            OnPropertyChanged(nameof(StatusText));
            Bind();
        }

        void ApplyAllMonths()
        {
            if (Options == null)
                return;
            OptionGuard = true;
            Options.SelectAllMonths();
            OptionGuard = false;
            DependencyObject root = ActiveViewControl as DependencyObject;
            if (root == null)
                return;
            root.Dispatcher.BeginInvoke(new Action(() => PushMonthChecks(root)), DispatcherPriority.ContextIdle);
        }

        void PushMonthChecks(DependencyObject root)
        {
            RepOps months = Options?.FindOption(MainGroupRevenuePolicy.MonthGroup);
            if (months?.Items == null || months.Items.Count == 0)
                return;
            List<object> all = months.Items.Cast<object>().ToList();
            OptionGuard = true;
            months.selindex = -1;
            months.selectedItem = all;
            OptionGuard = false;
            MonthOptionMark.Apply(root, months, all);
        }

        void Bind()
        {
            GridControl grid = FCtrl<GridControl>(GridName);
            if (grid == null || _page.Columns == null)
                return;
            DataTable table = new DataTable();
            table.Columns.Add("Look");
            foreach (MainGroupRevenueEngine.Column column in _page.Columns)
            {
                if (!table.Columns.Contains(column.Field))
                    table.Columns.Add(column.Field);
            }
            foreach (MainGroupRevenueEngine.Line line in _page.Lines)
            {
                DataRow row = table.NewRow();
                row["Look"] = line.Look ?? "";
                foreach (MainGroupRevenueEngine.Column column in _page.Columns)
                {
                    string value;
                    row[column.Field] = line.Values != null && line.Values.TryGetValue(column.Field, out value) ? value : "";
                }
                table.Rows.Add(row);
            }
            grid.BeginDataUpdate();
            try
            {
                grid.ItemsSource = null;
                grid.Columns.Clear();
                if (grid.View is TableView view)
                {
                    view.AllowEditing = false;
                    view.ShowGroupPanel = false;
                    view.NavigationStyle = GridViewNavigationStyle.Row;
                    view.AutoWidth = false;
                    view.IsColumnMenuEnabled = true;
                }
                foreach (MainGroupRevenueEngine.Column column in _page.Columns)
                {
                    grid.Columns.Add(new GridColumn
                    {
                        FieldName = column.Field,
                        Header = column.Caption,
                        Width = new GridColumnWidth(column.Width),
                        Fixed = column.Frozen ? FixedStyle.Left : FixedStyle.None,
                        AllowSorting = DevExpress.Utils.DefaultBoolean.True,
                        AllowColumnFiltering = DevExpress.Utils.DefaultBoolean.True,
                        ReadOnly = true,
                        CellStyle = Cell(column.Amount)
                    });
                }
                BudgetGridMenu.Bind(grid, table.DefaultView);
            }
            finally
            {
                grid.EndDataUpdate();
            }
        }

        static Style Cell(bool amount)
        {
            Style style = new Style(typeof(LightweightCellEditor));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brush("#E8F4FC")));
            style.Setters.Add(new Setter(Control.ForegroundProperty, Brush("#111827")));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, amount ? HorizontalAlignment.Right : HorizontalAlignment.Left));
            Paint(style, "Tonaj", "#FBCFE8", FontWeights.Normal);
            Paint(style, "TonajTotal", "#F9A8D4", FontWeights.Bold);
            Paint(style, "Group", "#BFDBFE", FontWeights.Bold);
            Paint(style, "Detail", "#FFFFFF", FontWeights.Normal);
            Paint(style, "Total", "#FDE047", FontWeights.Bold);
            Paint(style, "Ratio", "#FBCFE8", FontWeights.SemiBold);
            return style;
        }

        static void Paint(Style style, string key, string back, FontWeight weight)
        {
            DataTrigger trigger = new DataTrigger { Binding = new Binding("RowData.Row.Look"), Value = key };
            trigger.Setters.Add(new Setter(Control.BackgroundProperty, Brush(back)));
            trigger.Setters.Add(new Setter(Control.FontWeightProperty, weight));
            style.Triggers.Add(trigger);
        }

        static SolidColorBrush Brush(string hex)
        {
            SolidColorBrush brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }

        void Preview()
        {
            if (_page.Lines == null || _page.Lines.Count == 0)
            {
                Warn(Text("Aktarılacak satır yok."));
                return;
            }
            string path = ExcelWrite.Prepare(MainGroupRevenueEngine.Menu + " " + Year.ToString(CultureInfo.InvariantCulture) + " " + ValueMode());
            using (XLWorkbook book = new XLWorkbook())
            {
                IXLWorksheet ws = book.Worksheets.Add("Gelir Bütçe");
                ws.Cell(1, 1).Value = Banner;
                ws.Range(1, 1, 1, Math.Max(1, _page.Columns.Count)).Merge();
                ws.Cell(1, 1).Style.Font.Bold = true;
                ws.Cell(1, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                for (int c = 0; c < _page.Columns.Count; c++)
                {
                    IXLCell head = ws.Cell(2, c + 1);
                    head.Value = _page.Columns[c].Caption ?? "";
                    head.Style.Font.Bold = true;
                }
                int rowNo = 3;
                foreach (MainGroupRevenueEngine.Line line in _page.Lines)
                {
                    string fill = Fill(line.Look);
                    bool bold = line.Look == "TonajTotal" || line.Look == "Group" || line.Look == "Total" || line.Look == "Ratio";
                    for (int c = 0; c < _page.Columns.Count; c++)
                    {
                        string value = "";
                        IXLCell cell = ws.Cell(rowNo, c + 1);
                        bool found = line.Values != null && line.Values.TryGetValue(_page.Columns[c].Field, out value);
                        if (_page.Columns[c].Amount)
                            ExcelWrite.DisplayNumber(cell, found ? value : "");
                        else
                            cell.Value = found ? value : "";
                        if (!string.IsNullOrEmpty(fill))
                            cell.Style.Fill.BackgroundColor = XLColor.FromHtml(fill);
                        if (bold)
                            cell.Style.Font.Bold = true;
                    }
                    rowNo++;
                }
                ReportStamp.Save(book, path);
            }
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }

        static string Fill(string look)
        {
            if (look == "Tonaj" || look == "Ratio")
                return "#FBCFE8";
            if (look == "TonajTotal")
                return "#F9A8D4";
            if (look == "Group")
                return "#BFDBFE";
            if (look == "Total")
                return "#FDE047";
            if (look == "Detail")
                return "#FFFFFF";
            return "#E8F4FC";
        }

        void ShowHelp()
        {
            Window window = new Window
            {
                Title = MainGroupRevenueEngine.Menu,
                Width = 760,
                Height = 560,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = new ScrollViewer
                {
                    Content = new TextBlock
                    {
                        Margin = new Thickness(16),
                        TextWrapping = TextWrapping.Wrap,
                        FontSize = 14,
                        Text = (string.IsNullOrWhiteSpace(InfoText) ? "" : InfoText.Trim() + "\r\n\r\n") +
                            "Gelir Bütçe Raporu\r\n\r\nDeğerler, tablodaki sayının kaynağını seçer. Varsayılan Fiili’dir. Fiili, Gerçek Değerler kümesindeki 6 ile başlayan gelirdir. Bütçe, onaylı gelir bütçe fişidir. Bütçe Fiili Karşılaştırma, her ayı bütçe, fiili, fark ve sapma olarak açar. Fark, fiili eksi bütçedir. Sapma, farkın bütçeye bölümüdür. Bütçe sıfırsa sapma çizgidir.\r\n\r\nGrup, hesap kartındaki bütçe ana grubudur. Grubu boş hesap Grupsuz satırında durur. Tablonun başında Aylık Yıkama KG durur. Ardından tanımlı bütün GL grupları GL01, GL02 sırasında ve Gelir (GL) Toplam, sonra tanımlı bütün GD grupları GD01, GD02 sırasında ve Gider (GD) Toplam gelir. Tutarı olmayan grup sıfır görünür.\r\n\r\nBütçede Aylık Yıkama KG, satış bütçesinin kilosudur. Fiilide fatura kilosudur. Her hizmet kendi satırındadır. Aylık Yıkama KG satırı bu hizmetlerin ay ay toplamıdır. Cari satırı olan hizmette cari miktarı alınır. Cari satır yoksa cari boş satırın miktarı alınır.\r\n\r\nGelir (GL) Toplam, kodu GL ile başlayan ana grupların ay ay toplamıdır. Gider (GD) Toplam, kodu GD ile başlayan ana grupların ay ay toplamıdır. GD satırının fiili tutarı ters işaretle yazılır. Eksi artı, artı eksi olur. Fark ve sapma bu fiili ile hesaplanır. Bütçe aynı kalır. Detay hesap satırı toplama ikinci kez girmez. GL ve GD dışında kalan grup kendi satırında durur, bu iki toplama girmez.\r\n\r\nBrüt Gelir Kg, Gelir (GL) Toplamın Aylık Yıkama KG’ye bölümüdür. Satış Fiyat Kg, 60 ile başlamayan geliri düşer. Net Gelir Kg, 610 iade ile 611 iskontoyu da düşer. Döviz Gelir, satış fiyat kg değerinin EUR kuruna bölümüdür. Bütçe kuru plan kurudur. Fiili kur, gerçekleşen EUR ortalamasıdır. Toplam hücresi ayların ortalaması değildir. Kg satırında dönem payı dönem kilosuna bölünür. Döviz satırında bu kg, sıfır olmayan kurların ortalamasına bölünür. Kilo veya kur sıfırsa hücre sıfırdır.\r\n\r\nAna Grup, her ana grubu tek satırda toplar. Detay Hesap, ana grup satırının altına o grubun hesaplarını yazar. Aylık on iki ayı açar. Yıllık yalnız toplam kolonunu bırakır. Dönemsel, seçilen ayları açar. Toplam, Ocak’tan işaretli son aya kadardır. Görünüm, dönem ve değerler fişi yeniden okumaz. Yıl ve Yenile yeniden okur."
                    }
                }
            };
            window.ShowDialog();
        }
    }
}
