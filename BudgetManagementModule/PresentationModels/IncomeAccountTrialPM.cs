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
using System.Windows.Input;
using System.Windows.Media;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using ClosedXML.Excel;
using DevExpress.Xpf.Grid;
using Prism.Ioc;
using Sentez.Common.Commands;
using Sentez.Common.ModuleBase;
using Sentez.Common.PresentationModels;
using Sentez.Common.Report;
using Sentez.Common.SystemServices;
using Sentez.Common.Utilities;
using Sentez.Data.BusinessObjects;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Gelir Hesaplar Mizan. Liste Seçenekleri Bütçe Kapak kabuğundadır. Yıl değişince fiş okunur. Dönem ve bakiye yeniden okumaz.</summary>
    public class IncomeAccountTrialPM : BudgetReportScreenPMBase
    {
        const string GridName = "gridIncomeAccountTrial";

        IncomeAccountTrialEngine.Source _source = new IncomeAccountTrialEngine.Source();
        IncomeAccountTrialEngine.Page _page = new IncomeAccountTrialEngine.Page();
        bool _gridHook;

        IncomeAccountTrialPolicy Options => Policy as IncomeAccountTrialPolicy;
        protected override string YearOptionName => IncomeAccountTrialPolicy.YearOption;

        public string Banner { get; private set; }
        public string InfoText { get; private set; } = "";
        public string StatusText { get; private set; } = "";

        public IncomeAccountTrialPM(IContainerExtension container) : base(container)
        {
        }

        public override void Init()
        {
            base.Init();
            Year = BudgetSettings.WorkingYear;
            Banner = BudgetTitle.Words(ReportScope.Menu);
            PmTitle = Text(ReportScope.Menu);
            RefreshBanner();
            EnsurePolicy();
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3981, "IncomeAccountTrialRefreshCommand", Text("Yenile"), p =>
            {
                IncomeAccountTrialEngine.Forget(BudgetDb.CompanyId, Year);
                LoadReport();
            }, null);
            CmdList.AddCmd(3982, "IncomeAccountTrialHelpCommand", Text("Açıklama"), p => ShowHelp(), null);
            CmdList.AddCmd(3983, "IncomeAccountTrialExcelCommand", Text("Excel Aktar"), p => Export(), null);
        }

        protected override void AfterViewLoaded()
        {
            ApplyAllMonths();
            HookGrid();
        }

        protected virtual IncomeAccountTrialEngine.Scope ReportScope => IncomeAccountTrialEngine.Scope.Income;

        protected override IncomeAccountTrialPolicy CreatePolicy()
        {
            return new IncomeAccountTrialPolicy(_container);
        }

        protected override void RefreshBanner()
        {
            Banner = BudgetTitle.Words(Year.ToString(CultureInfo.InvariantCulture) + " " + ReportScope.Menu);
            OnPropertyChanged(nameof(Banner));
        }

        protected override void LoadReport()
        {
            RefreshBanner();
            if (!PrepareActuals())
            {
                _source = new IncomeAccountTrialEngine.Source { Year = Year, Note = Text(ActualSnapshot.EmptyText) };
                PresentReport();
                return;
            }
            try
            {
                _source = IncomeAccountTrialEngine.Load(BudgetDb.CompanyId, Year, ReportScope);
            }
            catch (Exception ex)
            {
                _source = new IncomeAccountTrialEngine.Source { Year = Year, Note = ReadFailure(ex) };
            }
            PresentReport();
        }

        protected override void PresentReport()
        {
            string period = Options == null ? "Aylık" : Options.ReadString(IncomeAccountTrialPolicy.PeriodOption, "Aylık");
            string balance = Options == null ? "Bakiye Hesaplanmasın" : Options.ReadString(IncomeAccountTrialPolicy.BalanceOption, "Bakiye Hesaplanmasın");
            int[] months = Options == null ? Enumerable.Range(1, 12).ToArray() : Options.ReadMonths();
            _page = IncomeAccountTrialEngine.Present(_source, period, months, balance);
            InfoText = _page.Note ?? "";
            int accounts = _page.Lines.Count(line => line.Look == "Line" || line.Look == "Loose");
            int loose = _page.Lines.Count(line => line.Look == "Loose");
            StatusText = accounts == 0 && !string.IsNullOrWhiteSpace(InfoText)
                ? InfoText
                : accounts.ToString(CultureInfo.InvariantCulture) + " hesap"
                    + (loose == 0 ? "" : " · " + loose.ToString(CultureInfo.InvariantCulture) + " ana grupsuz");
            OnPropertyChanged(nameof(InfoText));
            OnPropertyChanged(nameof(StatusText));
            Bind();
        }

        void Bind()
        {
            GridControl grid = FCtrl<GridControl>(GridName);
            if (grid == null || _page.Columns == null)
                return;
            DataTable table = new DataTable();
            table.Columns.Add("Look");
            table.Columns.Add("AccountId");
            foreach (IncomeAccountTrialEngine.Column column in _page.Columns)
            {
                if (!table.Columns.Contains(column.Field))
                    table.Columns.Add(column.Field);
            }
            foreach (IncomeAccountTrialEngine.Line line in _page.Lines)
            {
                DataRow row = table.NewRow();
                row["Look"] = line.Look ?? "";
                string accountId;
                row["AccountId"] = line.Values != null && line.Values.TryGetValue("AccountId", out accountId) ? accountId : "";
                foreach (IncomeAccountTrialEngine.Column column in _page.Columns)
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
                    view.RowStyle = RowLook();
                }
                foreach (IncomeAccountTrialEngine.Column column in _page.Columns)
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
                        CellStyle = Cell(column)
                    });
                }
                BudgetGridMenu.Bind(grid, table.DefaultView);
                HookGrid();
            }
            finally
            {
                grid.EndDataUpdate();
            }
        }

        void HookGrid()
        {
            GridControl grid = FCtrl<GridControl>(GridName);
            if (grid == null || _gridHook)
                return;
            _gridHook = true;
            grid.ContextMenu = BuildMenu();
            grid.MouseDoubleClick += OnMonthDoubleClick;
            grid.PreviewKeyDown += OnGridKey;
            grid.MouseRightButtonDown += OnRightClick;
        }

        ContextMenu BuildMenu()
        {
            ContextMenu menu = new ContextMenu();
            MenuItem card = new MenuItem { Header = Text("Hesap Kartı") + " (Shift+F9)" };
            card.Click += (s, e) => OpenAccount(false);
            MenuItem extre = new MenuItem { Header = Text("Hesap Kartı Ekstresi") + " (Ctrl+E)" };
            extre.Click += (s, e) => OpenAccount(true);
            menu.Items.Add(card);
            menu.Items.Add(extre);
            menu.Opened += (s, e) =>
            {
                bool enabled = FocusedAccountId() > 0;
                card.IsEnabled = enabled;
                extre.IsEnabled = enabled;
            };
            return menu;
        }

        void OnRightClick(object sender, MouseButtonEventArgs e)
        {
            GridControl grid = sender as GridControl;
            TableView view = grid?.View as TableView;
            if (view == null)
                return;
            TableViewHitInfo hit = view.CalcHitInfo(e.OriginalSource as DependencyObject);
            if (hit != null && hit.InRow)
                view.FocusedRowHandle = hit.RowHandle;
        }

        void OnGridKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.F9 && Keyboard.Modifiers == ModifierKeys.Shift)
            {
                e.Handled = true;
                OpenAccount(false);
                return;
            }
            if (e.Key == Key.E && Keyboard.Modifiers == ModifierKeys.Control)
            {
                e.Handled = true;
                OpenAccount(true);
            }
        }

        void OnMonthDoubleClick(object sender, MouseButtonEventArgs e)
        {
            string period = Options == null ? "Aylık" : Options.ReadString(IncomeAccountTrialPolicy.PeriodOption, "Aylık");
            if (string.Equals(period, "Yıllık", StringComparison.CurrentCultureIgnoreCase))
                return;
            GridControl grid = sender as GridControl;
            TableView view = grid?.View as TableView;
            if (view == null)
                return;
            TableViewHitInfo hit = view.CalcHitInfo(e.OriginalSource as DependencyObject);
            if (hit == null || !hit.InRow || hit.Column == null)
                return;
            int month = MonthOf(hit.Column.FieldName);
            if (month == 0)
                return;
            DataRow row = (grid.GetRow(hit.RowHandle) as DataRowView)?.Row;
            int accountId = AccountIdOf(row);
            if (accountId <= 0)
                return;
            try
            {
                DataTable moves = IncomeAccountTrialEngine.Movements(BudgetDb.CompanyId, Year, accountId, month);
                IncomeAccountTrialMoves.Show(Year, month, CellText(row, "AccountCode"), CellText(row, "AccountName"), moves);
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
            }
        }

        void OpenAccount(bool extract)
        {
            int accountId = FocusedAccountId();
            if (accountId <= 0)
            {
                StatusText = Text("Hesap kartı ve ekstre için hesap satırı seçin.");
                OnPropertyChanged(nameof(StatusText));
                return;
            }
            try
            {
                if (extract)
                {
                    SysMng.Instance.SysCmdList["GLAccountExtreDetailCommand"].Execute(new SysCommandParam { itemID = accountId });
                    return;
                }
                short module = (short)Modules.GLModule;
                SysCommandParam param = new SysCommandParam("GLAccount", "GLAccountPM",
                    new PmParam("GLAccountPM", "BOCardContext") { Name = "GLAccountPM", Tag = accountId, Tag2 = accountId },
                    "GLAccountBO", new BoParam { ActiveRecordId = accountId, LogicalModuleId = module }, "", "")
                {
                    logicalModuleID = module,
                    moduleID = module,
                    secID = 1,
                    subsecID = 0
                };
                SysMng.Instance.GetCmd("CmdGeneralOpen").Execute(param);
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
            }
        }

        int FocusedAccountId()
        {
            GridControl grid = FCtrl<GridControl>(GridName);
            return AccountIdOf((grid?.CurrentItem as DataRowView)?.Row);
        }

        static int AccountIdOf(DataRow row)
        {
            if (row == null || !row.Table.Columns.Contains("AccountId"))
                return 0;
            return BudgetDb.Int(row["AccountId"]);
        }

        static string CellText(DataRow row, string field)
        {
            if (row == null || !row.Table.Columns.Contains(field))
                return "";
            return BudgetDb.Str(row[field]);
        }

        static int MonthOf(string field)
        {
            if (string.IsNullOrEmpty(field) || field.Length < 2)
                return 0;
            char kind = field[0];
            if (kind != 'D' && kind != 'C' && kind != 'B' && kind != 'K')
                return 0;
            int month;
            if (!int.TryParse(field.Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out month))
                return 0;
            return month >= 1 && month <= 12 ? month : 0;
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
            MonthOptionMark.Later(root, () => PushMonthChecks(root));
        }

        void PushMonthChecks(DependencyObject root)
        {
            RepOps months = Options?.FindOption(IncomeAccountTrialPolicy.MonthGroup);
            if (months?.Items == null || months.Items.Count == 0)
                return;
            List<object> all = months.Items.Cast<object>().ToList();
            OptionGuard = true;
            months.selindex = -1;
            months.selectedItem = all;
            OptionGuard = false;
            MonthOptionMark.Push(root, months, all);
        }

        static Style Cell(IncomeAccountTrialEngine.Column column)
        {
            Style style = new Style(typeof(LightweightCellEditor));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brush("#E8F4FC")));
            style.Setters.Add(new Setter(Control.ForegroundProperty, Brush("#111827")));
            if (column.Center)
            {
                style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Center));
                style.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.Bold));
            }
            else
            {
                style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, column.Amount ? HorizontalAlignment.Right : HorizontalAlignment.Left));
            }
            DataTrigger loose = new DataTrigger { Binding = new Binding("RowData.Row.Look"), Value = "Loose" };
            loose.Setters.Add(new Setter(Control.BackgroundProperty, Brush("#FFEDD5")));
            loose.Setters.Add(new Setter(Control.ForegroundProperty, Brush("#9A3412")));
            style.Triggers.Add(loose);
            DataTrigger total = new DataTrigger { Binding = new Binding("RowData.Row.Look"), Value = "Total" };
            total.Setters.Add(new Setter(Control.BackgroundProperty, Brush("#FDE047")));
            total.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.Bold));
            style.Triggers.Add(total);
            return style;
        }

        static Style RowLook()
        {
            Style style = new Style(typeof(RowControl));
            DataTrigger loose = new DataTrigger { Binding = new Binding("Row.Look"), Value = "Loose" };
            loose.Setters.Add(new Setter(Control.BackgroundProperty, Brush("#FFEDD5")));
            loose.Setters.Add(new Setter(Control.ForegroundProperty, Brush("#9A3412")));
            style.Triggers.Add(loose);
            DataTrigger total = new DataTrigger { Binding = new Binding("Row.Look"), Value = "Total" };
            total.Setters.Add(new Setter(Control.BackgroundProperty, Brush("#FDE047")));
            total.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.Bold));
            style.Triggers.Add(total);
            return style;
        }

        static SolidColorBrush Brush(string hex)
        {
            SolidColorBrush brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }

        void Export()
        {
            if (_page.Lines == null || _page.Lines.Count == 0)
            {
                Warn(Text("Aktarılacak satır yok."));
                return;
            }
            string path = ExcelWrite.Prepare(ReportScope.Menu + " " + Year.ToString(CultureInfo.InvariantCulture));
            using (XLWorkbook book = new XLWorkbook())
            {
                IXLWorksheet ws = book.Worksheets.Add("Mizan");
                int width = Math.Max(1, _page.Columns.Count);
                ws.Cell(1, 1).Value = Banner;
                ws.Range(1, 1, 1, width).Merge();
                ws.Cell(1, 1).Style.Font.Bold = true;
                ws.Cell(1, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                ws.Cell(1, 1).Style.Fill.BackgroundColor = XLColor.White;
                for (int c = 0; c < _page.Columns.Count; c++)
                {
                    IXLCell head = ws.Cell(2, c + 1);
                    head.Value = _page.Columns[c].Caption ?? "";
                    head.Style.Fill.BackgroundColor = XLColor.FromHtml(_page.Columns[c].HeaderBack ?? "#FDE047");
                    head.Style.Font.Bold = true;
                    head.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                }
                int rowNo = 3;
                foreach (IncomeAccountTrialEngine.Line line in _page.Lines)
                {
                    string fill = line.Look == "Total" ? "#FDE047" : line.Look == "Loose" ? "#FFEDD5" : "#E8F4FC";
                    bool bold = line.Look == "Total";
                    for (int c = 0; c < _page.Columns.Count; c++)
                    {
                        string value = "";
                        IXLCell cell = ws.Cell(rowNo, c + 1);
                        bool found = line.Values != null && line.Values.TryGetValue(_page.Columns[c].Field, out value);
                        if (_page.Columns[c].Amount)
                            ExcelWrite.DisplayNumber(cell, found ? value : "");
                        else
                            cell.Value = found ? value : "";
                        cell.Style.Fill.BackgroundColor = XLColor.FromHtml(fill);
                        if (bold || _page.Columns[c].Center)
                            cell.Style.Font.Bold = true;
                        if (_page.Columns[c].Center)
                            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                        else if (_page.Columns[c].Amount)
                            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                    }
                    rowNo++;
                }
                ReportStamp.Save(book, path);
            }
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }

        void ShowHelp()
        {
            Window window = new Window
            {
                Title = ReportScope.Menu,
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
                        Text =
                            (string.IsNullOrWhiteSpace(InfoText) ? "" : InfoText.Trim() + "\r\n\r\n") +
                            "Giriş. Satır, " + ReportScope.AccountBand + " ile başlayan bir hesaptır. Hesap kodunun solunda bütçe ana grubunun kodu ve adı durur. Grubu boş hesapta bu iki kolon boş kalır ve satır turuncu boyanır. Her ay iki kolondur: Borç ve Alacak. Tutar, o ayın onaylı muhasebe fişindeki borç ve alacak toplamıdır. Listenin son satırı Rapor Toplamı’dır. Sarı satır, görünen her borç ve alacak kolonunun toplamıdır. Bakiye açıksa tür, bu toplamdan yazılır.\r\n\r\n" +
                            "Sıra. Önce GL grupları, gelir sıra numarasına göre. Sonra GL ve GD dışında kalan gruplar. En sonda GD grupları, gider sıra numarasına göre. Numarası boş ya da sıfır olan grup kendi tarafının sonunda, koduna göre durur. Aynı grupta hesaplar kod sırasındadır.\r\n\r\n" +
                            "Dönem. Aylık on iki ayı açar. Yıllık yalnız toplam borç ve toplam alacağı bırakır. Dönemsel, seçilen ayları açar. Toplam, Ocak’tan işaretli son aya kadardır.\r\n\r\n" +
                            "Bakiye. Üç değer vardır. Bakiye Hesaplanmasın kolonu açmaz. Toplam Bakiye yalnız toplamdan yazar. Aylık Bakiye her ayın bakiyesini ve toplam bakiyeyi yazar. Borç büyükse BB, alacak büyükse AB. Eşitse tutar sıfır, tür boştur.\r\n\r\n" +
                            "Excel. Excel, ekrandaki ayları ve açık bakiye kolonlarını dosyaya yazar ve açar.\r\n\r\n" +
                            "Hesap. Satırda sağ tuş Hesap Kartı ve Hesap Kartı Ekstresi açar. Shift+F9 hesap kartını, Ctrl+E ekstreyi açar. Aylık ve dönemsel görünümde ay hücresine çift tıklanınca o hesabın o aydaki onaylı fiili hareketleri gelir."
                    }
                }
            };
            window.ShowDialog();
        }
    }
}
