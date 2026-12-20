using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using BudgetManagementModule.Services.Workbook;
using DevExpress.Utils;
using DevExpress.Xpf.Editors;
using DevExpress.Xpf.Editors.Settings;
using DevExpress.Xpf.Grid;
using DevExpress.Xpf.Grid.Themes;
using Microsoft.Win32;
using Prism.Ioc;
using Sentez.BudgetManagementModule;
using Sentez.Common.Commands;
using Sentez.Common.ModuleBase;
using Sentez.Common.PresentationModels;
using Sentez.Data.BusinessObjects;

namespace BudgetManagementModule.PresentationModels
{

    /// <summary>
    /// Bütçe Rapor Kitabı: altta sekmeli, Excel sayfası düzeninde bütçe/fiili sayfaları.
    /// Her sekme kendi dönemini, gösterimini, filtrelerini ve alt sekmesini saklar. Veritabanı okumaları yıl değişene veya Yenile'ye kadar bellekte tutulur.
    /// </summary>

    public partial class BudgetWorkbookPM : BudgetPMBase
    {
        const string GridName = "gridWorkbook";

        readonly Dictionary<string, WorkbookState> _states = new Dictionary<string, WorkbookState>(StringComparer.Ordinal);
        readonly Dictionary<string, object> _cache = new Dictionary<string, object>(StringComparer.Ordinal);
        Dictionary<string, WorkbookColumn> _columns = new Dictionary<string, WorkbookColumn>(StringComparer.Ordinal);
        WorkbookResult _current;
        bool _syncing;

        public IReadOnlyList<IWorkbookPage> Pages => WorkbookPages.All;

        public List<string> SpanList { get; } = new List<string>();

        public List<string> LayoutList { get; } = new List<string>();

        public List<string> CompareTypeList { get; } = new List<string>();

        static readonly int[] CompareTypes = { 1, 2, 5, 10 };

        public ObservableCollection<WorkbookMonthChoice> MonthChoices { get; } = new ObservableCollection<WorkbookMonthChoice>();

        public ObservableCollection<WorkbookSubTab> SubTabs { get; } = new ObservableCollection<WorkbookSubTab>();

        public ObservableCollection<WorkbookFooterLine> FooterLines { get; } = new ObservableCollection<WorkbookFooterLine>();

        IWorkbookPage _selectedPage;
        public IWorkbookPage SelectedPage
        {
            get { return _selectedPage; }
            set
            {
                if (_selectedPage == value)
                    return;
                _selectedPage = value;
                OnPropertyChanged(nameof(SelectedPage));
                SyncFromState();
                Show();
            }
        }

        WorkbookState State
        {
            get
            {
                if (_selectedPage == null)
                    return null;
                return StateOf(_selectedPage);
            }
        }

        WorkbookState StateOf(IWorkbookPage page)
        {
            if (!_states.TryGetValue(page.Key, out WorkbookState state))
            {
                state = new WorkbookState { Span = page.DefaultSpan };
                if ((page.Features & WorkbookFeatures.Editable) == WorkbookFeatures.Editable)
                    state.HideIdle = false;
                _states.Add(page.Key, state);
            }
            return state;
        }

        bool Has(WorkbookFeatures feature)
        {
            return _selectedPage != null && (_selectedPage.Features & feature) == feature;
        }

        public bool HasLayout => Has(WorkbookFeatures.Layout);
        public bool HasRowFilters => Has(WorkbookFeatures.RowFilters);
        public bool HasBalanceFilter => Has(WorkbookFeatures.BalanceFilter);
        public bool HasActualButton => Has(WorkbookFeatures.ActualButton);
        public bool HasAccountToggles => Has(WorkbookFeatures.AccountToggles);
        public bool HasMeasures => Has(WorkbookFeatures.Measures);
        public bool HasCompareType => Has(WorkbookFeatures.CompareType);
        public bool HasExpenseEntry => Has(WorkbookFeatures.ExpenseEntry);
        public bool HasIncomeEntry => Has(WorkbookFeatures.IncomeEntry);
        public bool IsSeasonal => State?.Span == WorkbookSpan.Seasonal;
        public bool HasSubTabs => SubTabs.Count > 0;
        public bool HasFooter => FooterLines.Count > 0;

        public int SpanIndex
        {
            get { return (int)(State?.Span ?? WorkbookSpan.Yearly); }
            set { Update(s => (int)s.Span == value, s => s.Span = (WorkbookSpan)value, nameof(SpanIndex), nameof(IsSeasonal)); }
        }

        public int LayoutIndex
        {
            get { return (int)(State?.Layout ?? WorkbookLayout.Column); }
            set { Update(s => (int)s.Layout == value, s => s.Layout = (WorkbookLayout)value, nameof(LayoutIndex)); }
        }

        public bool HideZeroBudget
        {
            get { return State?.HideZeroBudget ?? false; }
            set { Update(s => s.HideZeroBudget == value, s => s.HideZeroBudget = value, nameof(HideZeroBudget)); }
        }

        public bool HideZeroActual
        {
            get { return State?.HideZeroActual ?? false; }
            set { Update(s => s.HideZeroActual == value, s => s.HideZeroActual = value, nameof(HideZeroActual)); }
        }

        public bool HideIdle
        {
            get { return State?.HideIdle ?? false; }
            set { Update(s => s.HideIdle == value, s => s.HideIdle = value, nameof(HideIdle)); }
        }

        public bool HideZeroBalance
        {
            get { return State?.HideZeroBalance ?? false; }
            set { Update(s => s.HideZeroBalance == value, s => s.HideZeroBalance = value, nameof(HideZeroBalance)); }
        }

        public bool ShowMainGroup
        {
            get { return State?.ShowMainGroup ?? true; }
            set { Update(s => s.ShowMainGroup == value, s => s.ShowMainGroup = value, nameof(ShowMainGroup)); }
        }

        public bool ShowCostCenter
        {
            get { return State?.ShowCostCenter ?? true; }
            set { Update(s => s.ShowCostCenter == value, s => s.ShowCostCenter = value, nameof(ShowCostCenter)); }
        }

        public bool ShowAmount
        {
            get { return State?.ShowAmount ?? true; }
            set { Update(s => s.ShowAmount == value, s => s.ShowAmount = value, nameof(ShowAmount)); }
        }

        public bool ShowQuantity
        {
            get { return State?.ShowQuantity ?? true; }
            set { Update(s => s.ShowQuantity == value, s => s.ShowQuantity = value, nameof(ShowQuantity)); }
        }

        public bool ShowPrice
        {
            get { return State?.ShowPrice ?? true; }
            set { Update(s => s.ShowPrice == value, s => s.ShowPrice = value, nameof(ShowPrice)); }
        }

        public int CompareTypeIndex
        {
            get { return Math.Max(0, Array.IndexOf(CompareTypes, State?.CompareType ?? 2)); }
            set
            {
                int type = value >= 0 && value < CompareTypes.Length ? CompareTypes[value] : 2;
                Update(s => s.CompareType == type, s => s.CompareType = type, nameof(CompareTypeIndex));
            }
        }

        public bool AllMonths
        {
            get { return State != null && State.Months.Skip(1).All(m => m); }
            set
            {
                WorkbookState state = State;
                if (state == null || _syncing)
                    return;
                for (int m = 1; m <= 12; m++)
                    state.Months[m] = value;
                SyncMonths();
                Show();
            }
        }

        WorkbookSubTab _selectedSubTab;
        public WorkbookSubTab SelectedSubTab
        {
            get { return _selectedSubTab; }
            set
            {
                if (_selectedSubTab == value)
                    return;
                _selectedSubTab = value;
                OnPropertyChanged(nameof(SelectedSubTab));
                WorkbookState state = State;
                if (_syncing || state == null || value == null)
                    return;
                state.SubTab = value.Key;
                if (Has(WorkbookFeatures.Editable))
                    state.ActualLoaded = false;
                Show();
            }
        }

        string _statusText;
        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        public BudgetWorkbookPM(IContainerExtension container)
            : base(container)
        {
        }

        public override void Init()
        {
            base.Init();
            SpanList.Clear();
            SpanList.Add(Text("Yıllık"));
            SpanList.Add(Text("Aylık"));
            SpanList.Add(Text("Dönemsel"));
            LayoutList.Clear();
            LayoutList.Add(Text("Satır"));
            LayoutList.Add(Text("Sütun"));
            CompareTypeList.Clear();
            CompareTypeList.Add(Text("1 - Hizmet / miktar"));
            CompareTypeList.Add(Text("2 - Hesap / proje / masraf yeri / tutar"));
            CompareTypeList.Add(Text("5 - Departman / kişi"));
            CompareTypeList.Add(Text("10 - Döviz / kur"));
            MonthChoices.Clear();
            for (int m = 1; m <= 12; m++)
                MonthChoices.Add(new WorkbookMonthChoice(m, Text(BudgetManagementConsts.MonthName(m)), MonthChanged));
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3781, "WorkbookRefreshCommand", Text("Yenile"), p => Refresh(), null);
            CmdList.AddCmd(3782, "WorkbookActualCommand", Text("Veri alma (Fiili)"), p => LoadActual(), null);
            CmdList.AddCmd(3783, "WorkbookPreviewCommand", Text("Önizleme"), p => Preview(), null);
            CmdList.AddCmd(3784, "WorkbookExcelCommand", Text("Excel'e aktar"), p => ExportExcel(), null);
            CmdList.AddCmd(3785, "WorkbookExpenseEntryCommand", Text("Gider bütçe girişi"), p => OpenScreen("ExpenseBudgetViewW", "ExpenseBudgetPM", "Muhasebe Gider Bütçesi", BudgetManagementModuleSecurityItems.ExpenseBudget), null);
            CmdList.AddCmd(3786, "WorkbookIncomeEntryCommand", Text("Gelir bütçe girişi"), p => OpenScreen("IncomeBudgetViewW", "IncomeBudgetPM", "Muhasebe Gelir Bütçesi", BudgetManagementModuleSecurityItems.IncomeBudget), null);
            CmdList.AddCmd(3787, "WorkbookIncomeSkeletonCommand", Text("İskelet oluştur"), p => OpenSkeleton(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = Text("Bütçe Rapor Kitabı");
            GridControl grid = FCtrl<GridControl>(GridName);
            if (grid != null)
            {
                grid.CustomColumnDisplayText -= Grid_CustomColumnDisplayText;
                grid.CustomColumnDisplayText += Grid_CustomColumnDisplayText;
                grid.PreviewMouseRightButtonDown -= Grid_PreviewMouseRightButtonDown;
                grid.PreviewMouseRightButtonDown += Grid_PreviewMouseRightButtonDown;
                grid.MouseDoubleClick -= Grid_MouseDoubleClick;
                grid.MouseDoubleClick += Grid_MouseDoubleClick;
                if (grid.View is TableView view)
                {
                    view.ShowingEditor -= View_ShowingEditor;
                    view.ShowingEditor += View_ShowingEditor;
                    view.CellValueChanged -= View_CellValueChanged;
                    view.CellValueChanged += View_CellValueChanged;
                }
                grid.ContextMenu = BuildContextMenu();
            }
            if (_selectedPage == null)
            {
                _selectedPage = Pages.FirstOrDefault();
                OnPropertyChanged(nameof(SelectedPage));
                SyncFromState();
            }
            Show();
        }

        protected override void OnYearChanged()
        {
            _cache.Clear();
            foreach (WorkbookState state in _states.Values)
                state.ActualLoaded = false;
            Show();
        }

        void Update(Func<WorkbookState, bool> same, Action<WorkbookState> apply, params string[] properties)
        {
            WorkbookState state = State;
            if (state == null || same(state))
                return;
            apply(state);
            foreach (string property in properties)
                OnPropertyChanged(property);
            if (!_syncing)
                Show();
        }

        void SyncFromState()
        {
            _syncing = true;
            try
            {
                foreach (string property in new[]
                {
                    nameof(SpanIndex), nameof(LayoutIndex), nameof(HideZeroBudget), nameof(HideZeroActual), nameof(HideIdle), nameof(HideZeroBalance),
                    nameof(ShowMainGroup), nameof(ShowCostCenter), nameof(ShowAmount), nameof(ShowQuantity), nameof(ShowPrice), nameof(CompareTypeIndex),
                    nameof(IsSeasonal), nameof(HasLayout), nameof(HasRowFilters), nameof(HasBalanceFilter), nameof(HasActualButton), nameof(HasAccountToggles),
                    nameof(HasMeasures), nameof(HasCompareType), nameof(HasExpenseEntry), nameof(HasIncomeEntry)
                })
                    OnPropertyChanged(property);
                SyncMonths();
            }
            finally
            {
                _syncing = false;
            }
        }

        void SyncMonths()
        {
            WorkbookState state = State;
            if (state == null)
                return;
            bool old = _syncing;
            _syncing = true;
            foreach (WorkbookMonthChoice choice in MonthChoices)
                choice.SetSilently(state.Months[choice.Number]);
            OnPropertyChanged(nameof(AllMonths));
            _syncing = old;
        }

        void MonthChanged(WorkbookMonthChoice choice)
        {
            WorkbookState state = State;
            if (_syncing || state == null)
                return;
            state.Months[choice.Number] = choice.IsSelected;
            _syncing = true;
            OnPropertyChanged(nameof(AllMonths));
            _syncing = false;
            Show();
        }

        WorkbookContext Context(IWorkbookPage page)
        {
            return new WorkbookContext { CompanyId = BudgetDb.CompanyId, Year = Year, State = StateOf(page), Cache = _cache };
        }

        string Subtitle(WorkbookState state)
        {
            string span = SpanList.Count > (int)state.Span ? SpanList[(int)state.Span] : string.Empty;
            if (state.Span == WorkbookSpan.Seasonal)
                span += " (" + string.Join(", ", Enumerable.Range(1, 12).Where(m => state.Months[m]).Select(m => Text(BudgetManagementConsts.MonthName(m)))) + ")";
            return Text("Yıl") + ": " + Year.ToString(CultureInfo.InvariantCulture) + "   " + Text("Dönem") + ": " + span;
        }

        void Refresh()
        {
            WorkbookState state = State;
            if (state == null)
                return;
            ActualSnapshot.ResetAsk();
            _cache.Clear();
            state.ActualLoaded = false;
            Show();
        }

        void LoadActual()
        {
            if (!CanUpdateActual)
            {
                Warn(Text("Fiili veri güncelleme yetkisi yok."));
                return;
            }
            WorkbookState state = State;
            if (state == null)
                return;
            _cache.Remove(CoverPage.BudgetCacheKey);
            _cache.Remove(CoverPage.ActualCacheKey);
            _cache.Remove(CoverIcmalPage.BudgetCacheKey);
            foreach (string key in _cache.Keys.Where(k => k.StartsWith(MainGroupPage.ActualCacheKey, StringComparison.Ordinal)).ToList())
                _cache.Remove(key);
            state.ActualLoaded = true;
            Show();
        }

        void Show()
        {
            if (_selectedPage == null || ActiveViewControl == null)
                return;
            if (!ActualSnapshot.Ensure(BudgetDb.CompanyId, Year))
            {
                _current = null;
                BindGrid(null);
                SyncSubTabs(null);
                SyncFooter(null);
                StatusText = Text(ActualSnapshot.EmptyText);
                return;
            }
            WorkbookState state = State;
            if (state.NoMonthSelected)
            {
                _current = null;
                BindGrid(null);
                SyncSubTabs(null);
                SyncFooter(null);
                StatusText = Text("Ay seçilmedi.");
                return;
            }

            try
            {
                _current = _selectedPage.Build(Context(_selectedPage));
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
                return;
            }
            SyncSubTabs(_current);
            SyncFooter(_current);
            try
            {
                BindGrid(_current);
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
                StatusText = Text("Izgara çizilemedi.") + " " + ex.Message;
                return;
            }
            string status = string.Format(Text("{0}: {1} satır. {2}"), _current.Title, _current.Table.Rows.Count, Subtitle(state));
            if (!string.IsNullOrEmpty(_current.Note))
                status += "   " + _current.Note;
            StatusText = status;
        }

        void SyncSubTabs(WorkbookResult result)
        {
            _syncing = true;
            try
            {
                SubTabs.Clear();
                if (result != null)
                    foreach (WorkbookSubTab tab in result.SubTabs)
                        SubTabs.Add(tab);
                WorkbookSubTab selected = SubTabs.FirstOrDefault(t => t.Key == (result?.SubTab ?? string.Empty)) ?? SubTabs.FirstOrDefault();
                _selectedSubTab = null;
                SelectedSubTab = selected;
                if (result != null && State != null)
                    State.SubTab = result.SubTab;
            }
            finally
            {
                _syncing = false;
            }
            OnPropertyChanged(nameof(HasSubTabs));
        }

        void SyncFooter(WorkbookResult result)
        {
            FooterLines.Clear();
            if (result != null)
                foreach (WorkbookFooterLine line in result.Footer)
                    FooterLines.Add(line);
            OnPropertyChanged(nameof(HasFooter));
        }

    }
}
