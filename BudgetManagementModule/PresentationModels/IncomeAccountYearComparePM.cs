using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using DevExpress.Xpf.Grid;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    public sealed class IncomeAccountYearComparePM : BudgetPMBase
    {
        const string GridName = "gridGelirYilKiyas";
        readonly ObservableCollection<LaundryMonth> _months = new ObservableCollection<LaundryMonth>();
        IncomeAccountYearCompareEngine.Source _source = new IncomeAccountYearCompareEngine.Source();
        IncomeAccountYearCompareEngine.Page _page = new IncomeAccountYearCompareEngine.Page();
        string _error;
        bool _ready;

        public ObservableCollection<LaundryMonth> Months => _months;
        public string[] PeriodList { get; } = { "Aylık", "Yıllık", "Dönemsel" };
        public string PathText { get { return IncomeAccountYearCompareEngine.Path; } }
        public string Banner { get; private set; } = IncomeAccountYearCompareEngine.Menu;
        public string InfoText { get; private set; } = "";
        string _statusText = "";
        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value ?? ""; OnPropertyChanged(nameof(StatusText)); }
        }
        public bool ShowMonthList { get { return _period == "Dönemsel"; } }

        string _period = "Aylık";
        public string Period
        {
            get { return _period; }
            set
            {
                if (_period == value)
                    return;
                _period = PeriodList.Contains(value) ? value : "Aylık";
                OnPropertyChanged(nameof(Period));
                OnPropertyChanged(nameof(ShowMonthList));
                if (_ready)
                    Present();
            }
        }

        public IncomeAccountYearComparePM(IContainerExtension container) : base(container)
        {
            for (int month = 1; month <= 12; month++)
                _months.Add(new LaundryMonth(month, BudgetManagementConsts.MonthName(month), true, OnMonth));
        }

        public override void Init()
        {
            base.Init();
            PmTitle = Text(IncomeAccountYearCompareEngine.Menu);
            Banner = BudgetTitle.Words(IncomeAccountYearCompareEngine.Menu + " " + BudgetSettings.WorkingYear.ToString(CultureInfo.InvariantCulture));
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3971, "IncomeAccountYearCompareRefreshCommand", Text("Yenile"), p => Load(), null);
            CmdList.AddCmd(3972, "IncomeAccountYearCompareHelpCommand", Text("Açıklama"), p => ShowHelp(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            _ready = true;
            Load();
        }

        void OnMonth()
        {
            if (_ready)
                Present();
        }

        void Load()
        {
            int year = BudgetSettings.WorkingYear;
            Banner = BudgetTitle.Words(IncomeAccountYearCompareEngine.Menu + " " + year.ToString(CultureInfo.InvariantCulture));
            OnPropertyChanged(nameof(Banner));
            _error = null;
            ActualSnapshot.ResetAsk();
            if (!ActualSnapshot.Ensure(BudgetDb.CompanyId, year))
            {
                _source = new IncomeAccountYearCompareEngine.Source { Year = year, PriorYear = year - 1, Archive = true };
                _error = Text(ActualSnapshot.EmptyText);
                Present();
                return;
            }
            try
            {
                _source = IncomeAccountYearCompareEngine.Load(BudgetDb.CompanyId, year);
            }
            catch (Exception ex)
            {
                _source = new IncomeAccountYearCompareEngine.Source { Year = year, PriorYear = year - 1, Archive = true };
                _error = ex.Message;
            }
            Present();
        }

        void Present()
        {
            _page = IncomeAccountYearCompareEngine.Present(_source, _period, _months.Where(month => month.IsSelected).Select(month => month.Number).ToList());
            InfoText = string.IsNullOrEmpty(_error) ? (_page.Info ?? "") : _error;
            StatusText = string.IsNullOrEmpty(_error) ? "" : _error;
            OnPropertyChanged(nameof(InfoText));
            Bind();
        }

        void Bind()
        {
            GridControl grid = FCtrl<GridControl>(GridName);
            if (grid == null || _page.Columns == null)
                return;
            DataTable table = new DataTable();
            table.Columns.Add("Look");
            foreach (IncomeAccountYearCompareEngine.Column column in _page.Columns)
            {
                if (!table.Columns.Contains(column.Field))
                    table.Columns.Add(column.Field);
            }
            foreach (IncomeAccountYearCompareEngine.Line line in _page.Lines)
            {
                DataRow row = table.NewRow();
                row["Look"] = line.Look ?? "";
                foreach (IncomeAccountYearCompareEngine.Column column in _page.Columns)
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
                }
                foreach (IncomeAccountYearCompareEngine.Column column in _page.Columns)
                {
                    grid.Columns.Add(new GridColumn
                    {
                        FieldName = column.Field,
                        Header = column.Caption,
                        Width = new GridColumnWidth(column.Width),
                        Fixed = column.Frozen ? FixedStyle.Left : FixedStyle.None,
                        AllowSorting = DevExpress.Utils.DefaultBoolean.False,
                        ReadOnly = true,
                        CellStyle = Cell(column.Tone, column.Field == "Sira")
                    });
                }
                BudgetGridMenu.Bind(grid, table.DefaultView);
            }
            finally
            {
                grid.EndDataUpdate();
            }
        }

        static Style Cell(string tone, bool sıra)
        {
            Style style = new Style(typeof(LightweightCellEditor));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brush(ToneColor(tone))));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, sıra ? HorizontalAlignment.Center : tone == "Identity" ? HorizontalAlignment.Left : HorizontalAlignment.Right));
            Paint(style, "HESAP");
            Paint(style, "ALT");
            return style;
        }

        static void Paint(Style style, string key)
        {
            ReportSectionPaint.Section section = ReportSectionPaint.Color(key, BudgetDb.CompanyId);
            if (section == null)
                return;
            DataTrigger trigger = new DataTrigger { Binding = new Binding("RowData.Row.Look"), Value = key };
            trigger.Setters.Add(new Setter(Control.BackgroundProperty, Brush(section.Back)));
            trigger.Setters.Add(new Setter(Control.ForegroundProperty, Brush(section.Fore)));
            if (section.Bold)
                trigger.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.Bold));
            style.Triggers.Add(trigger);
        }

        static string ToneColor(string tone)
        {
            if (tone == "Current")
                return "#D1FAE5";
            if (tone == "Prior")
                return "#DBEAFE";
            if (tone == "Diff")
                return "#FEF3C7";
            if (tone == "Rate")
                return "#EDE9FE";
            return "#FFFFFF";
        }

        static SolidColorBrush Brush(string hex)
        {
            SolidColorBrush brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }

        void ShowHelp()
        {
            Window window = new Window
            {
                Title = IncomeAccountYearCompareEngine.Menu,
                Width = 720,
                Height = 460,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = new ScrollViewer
                {
                    Content = new TextBlock
                    {
                        Margin = new Thickness(16),
                        TextWrapping = TextWrapping.Wrap,
                        FontSize = 14,
                        Text = (string.IsNullOrWhiteSpace(InfoText) ? "" : InfoText.Trim() + "\r\n\r\n") +
                            IncomeAccountYearCompareEngine.Menu + " — yıl kıyası\r\n\r\n" +
                            "Giriş. Bu ekran gelir bütçe raporunu seçili yıl ve önceki yıl için yan yana koyar. Dönem yılı seçili yıldır. Yanındaki yıl bir öncesidir.\r\n\r\n" +
                            "Hücre. Her ayda dört sayı durur: bu yıl, önceki yıl, fark ve yüzde. Önceki yıl arşivi yoksa o üç hücre çizgi kalır. Kur satırında toplam, ayların ortalamasıdır. Tutar satırında toplam, ayların birikimidir.\r\n\r\n" +
                            "Dönem. Aylık, dönemsel ve yıllık kolon düzeni bütçe raporuyla aynıdır. Cari kıyasta Yıkama KG ve tutar ayrı açılır."
                    }
                }
            };
            window.ShowDialog();
        }
    }
}
