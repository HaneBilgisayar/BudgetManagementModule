using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Media;
using System.Globalization;
using System.Windows.Threading;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using ClosedXML.Excel;
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;
using Sentez.Common.Report;
using Sentez.Localization;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>GENEL / ICMAL / KAPAK çalıştırma ekranı. Seçenekler OrderReceiptControlProcess ile aynı RepOps dock yerleşiminde.</summary>
    public class BudgetReportRunPM : BudgetPMBase
    {
        const string GridName = "gridBudgetReportRun";
        static readonly string[] PinnedFields = { "Sira", "GroupCode", "Label", "CostCenter", "Account" };

        protected string ReportCode { get; }

        DataTable _result;

        public DataView ResultView { get; private set; }

        protected BudgetReportRunPolicy _policy;
        public ReportBase ActivePolicy
        {
            get { return _policy; }
        }

        public bool IsGenel => string.Equals(ReportCode, BudgetReportCodes.Genel, StringComparison.OrdinalIgnoreCase);

        /// <summary>1 bütçe + fiili, 2 yalnız bütçe, 3 yalnız fiili.</summary>
        protected virtual int DefaultValueMode => 2;

        /// <summary>Bütçe Raporu ve Kapak fiiliyi bir kez okur. Seçenek değişimi yeniden okumaz.</summary>
        protected virtual bool KeepActual => false;

        /// <summary>Tahmini bütçe fiili, fark ve oran seçeneklerini kapatır.</summary>
        protected virtual bool BudgetValuesOnly => false;

        /// <summary>Fiili icmal bütçe, fark ve oran seçeneklerini kapatır.</summary>
        protected virtual bool ActualValuesOnly => false;

        /// <summary>Fiili Detay Raporu bütçe karşılaştırması. Evet ise fiili, bütçe, fark ve oran yan yana durur.</summary>
        protected virtual bool BudgetCompare => false;

        /// <summary>Yalnız fiili ızgarada Ana Grup kolonunu açık tutar.</summary>
        protected virtual bool ShowGroupCode => false;

        /// <summary>Masraf yeri kolonunu açar.</summary>
        protected virtual bool ShowCostCenterColumn => false;

        /// <summary>Hesap kolonunu açar.</summary>
        protected virtual bool ShowAccountColumn => false;

        /// <summary>Seçenek kaydı rapor kodundan ayrılır. Motor yine rapor kodunu okur.</summary>
        protected virtual string PolicyCode => ReportCode;

        /// <summary>Bütçe Raporu kataloğu yerine kayıtlı satır tanımını çalıştırır.</summary>
        protected virtual bool UseDefinedLines => false;

        protected virtual string BannerHeading => null;

        /// <summary>Yanlışsa fiili küme okunmaz. İkinci kolon başka kaynaktan gelir.</summary>
        protected virtual bool RequiresLiveActual => true;

        protected virtual bool ClosedSideReady => true;

        protected virtual string BudgetWord => "Bütçe";

        protected virtual string ActualWord => "Fiili";

        public virtual bool ShowLiveActualStamp => true;

        /// <summary>Seçilen veri değeri, rapor adının devamına yazılır.</summary>
        protected virtual bool ShowValueModeOnBanner => false;

        /// <summary>Toplamın sağında gelir ve gider dağılım oranı durur.</summary>
        protected virtual bool ShowShareColumn => false;

        protected virtual string ExtraStatus => null;

        /// <summary>Bütçe raporu yerleşiminden ayrı kayıt. Boşsa görünümdeki ad kullanılır.</summary>
        protected virtual string GridTableName => null;

        protected virtual string GridLayoutVersion => null;

        /// <summary>Kolon başlığı ve etiket kolonları Live öndeğerindedir.</summary>
        protected virtual bool PaintColumnHeaders => false;

        /// <summary>Ay adının altında fiili veri tipi durur.</summary>
        protected virtual bool StackValueType => false;

        protected virtual void CustomizePolicy()
        {
        }

        protected virtual BudgetReportRunResult CustomReport(bool includeActual)
        {
            return null;
        }

        BudgetReportRunResult _cached;
        bool _hasActual;
        bool _optionGuard;
        readonly Dictionary<string, string> _choiceStamp = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        bool NeedsActual => KeepActual || ValueMode != 2;

        int ValueMode
        {
            get
            {
                if (ActualValuesOnly)
                    return BudgetCompare ? 1 : 3;
                return _policy?.ReadInt(BudgetReportRunPolicy.ValueModeOption, DefaultValueMode) ?? DefaultValueMode;
            }
        }

        bool ShowVariance => BudgetCompare || _policy == null || _policy.ReadInt(BudgetReportRunPolicy.VarianceOption, 1) == 1;

        bool ShowRate => BudgetCompare || _policy == null || _policy.ReadInt(BudgetReportRunPolicy.RateOption, 1) == 1;

        protected string Period => _policy?.ReadString(BudgetReportRunPolicy.PeriodOption, "Aylık") ?? "Aylık";

        bool ShowAccount => !IsGenel || (_policy?.ReadChecked(BudgetReportRunPolicy.ShowAccountOption, true) ?? true);

        bool ShowCostCenter => !IsGenel || (_policy?.ReadChecked(BudgetReportRunPolicy.ShowCostCenterOption, true) ?? true);

        bool GroupByReportCard => IsGenel && (_policy?.ReadChecked(BudgetReportRunPolicy.GroupByOption, false) ?? false);

        bool HideUnbudgeted => (_policy?.ReadInt(BudgetReportRunPolicy.HideUnbudgetedOption, 1) ?? 1) == 1;

        string _statusText;
        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        string _actualReadText = "—";
        public string ActualReadText
        {
            get { return _actualReadText; }
            private set
            {
                _actualReadText = value;
                OnPropertyChanged(nameof(ActualReadText));
            }
        }

        public BudgetReportRunPM(IContainerExtension container) : this(container, BudgetReportCodes.Genel) { }

        public BudgetReportRunPM(IContainerExtension container, string reportCode) : base(container)
        {
            ReportCode = string.IsNullOrWhiteSpace(reportCode) ? BudgetReportCodes.Genel : reportCode.Trim();
        }

        public override void Init()
        {
            base.Init();
            PmTitle = TitleFor(ReportCode);
            EnsurePolicy();
            ApplyHeaderDefaultsToPolicy();
            SyncYearFromPolicy();
            RememberChoices();
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3904, "BudgetReportRunRefreshCommand", SLanguage.GetString("Yenile"), p => Rebuild(true), null);
            CmdList.AddCmd(3905, "BudgetReportRunExcelCommand", SLanguage.GetString("Excel'e aktar"), p => ExportExcel(), null);
            CmdList.AddCmd(3906, "BudgetReportRunActualCommand", SLanguage.GetString("Fiili Değerlerin Okuma Tarihi"), p => RefreshActual(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            PrepareGridIdentity(sender as FrameworkElement);
            base._view_Loaded(sender, e);
            PrepareGridIdentity(ActiveViewControl as FrameworkElement);
            LiveLayoutPanel options = FCtrl("WorkListOptionsPanel") as LiveLayoutPanel;
            if (options != null)
            {
                options.Visibility = Visibility.Visible;
                if (_policy != null)
                    _policy.OptionsPanelExpanded = true;
            }
            Rebuild(false);
            if (WantsAllMonths(Period))
                ApplyAllMonths();
        }

        protected override void OnYearChanged()
        {
            if (_policy != null && !_optionGuard)
            {
                _optionGuard = true;
                RepOps yearOps = _policy.FindOption(BudgetReportRunPolicy.YearOption);
                yearOps?.SelItem(Year);
                _optionGuard = false;
            }
            if (ActiveViewControl != null)
                Rebuild(true);
        }

        void EnsurePolicy()
        {
            if (_policy != null)
                return;
            _policy = new BudgetReportRunPolicy(_container, PolicyCode, DefaultValueMode, IsGenel);
            _policy.LoadOptions();
            if (BudgetValuesOnly)
                _policy.KeepBudgetValues();
            if (ActualValuesOnly)
                _policy.KeepActualValues();
            CustomizePolicy();
            HashSet<RepOps> hooked = new HashSet<RepOps>();
            _policy.VisitAllOptions(ops =>
            {
                if (ops == null || !hooked.Add(ops))
                    return;
                ops.PropertyChanged += Option_PropertyChanged;
            });
            OnPropertyChanged(nameof(ActivePolicy));
        }

        protected void RunQuiet(Action action)
        {
            if (action == null)
                return;
            bool previous = _optionGuard;
            _optionGuard = true;
            try
            {
                action();
            }
            finally
            {
                _optionGuard = previous;
                RememberChoices();
            }
        }

        void Option_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (_optionGuard || ActiveViewControl == null)
                return;
            if (e.PropertyName != "selectedItem" && e.PropertyName != "IsChecked" && e.PropertyName != "selindex")
                return;

            RepOps ops = sender as RepOps;
            if (SameChoice(ops))
                return;

            _policy?.SyncDependentVisibility();
            string name = ops?.Name ?? string.Empty;
            if (string.Equals(name, BudgetReportRunPolicy.YearOption, StringComparison.OrdinalIgnoreCase))
            {
                SyncYearFromPolicy();
                Rebuild(true);
                return;
            }

            if (string.Equals(name, BudgetReportRunPolicy.PeriodOption, StringComparison.OrdinalIgnoreCase))
            {
                if (WantsAllMonths(Period))
                    ApplyAllMonths();
                Present();
                return;
            }

            if (string.Equals(name, BudgetReportRunPolicy.ValueModeOption, StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, BudgetReportRunPolicy.ShowAccountOption, StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, BudgetReportRunPolicy.ShowCostCenterOption, StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, BudgetReportRunPolicy.GroupByOption, StringComparison.OrdinalIgnoreCase))
            {
                if (NeedsActual && !_hasActual)
                    Rebuild(true);
                else if (IsGenel && (name == BudgetReportRunPolicy.ShowAccountOption
                    || name == BudgetReportRunPolicy.ShowCostCenterOption
                    || name == BudgetReportRunPolicy.GroupByOption))
                    Rebuild(false);
                else
                    Present();
                return;
            }

            if (string.Equals(name, BudgetReportRunPolicy.ClosePeriodOption, StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, BudgetReportRunPolicy.ReportShapeOption, StringComparison.OrdinalIgnoreCase))
            {
                Rebuild(false);
                return;
            }

            Present();
        }

        static bool WantsAllMonths(string period)
        {
            return string.Equals(period, "Aylık", StringComparison.CurrentCultureIgnoreCase)
                || string.Equals(period, "Dönemsel", StringComparison.CurrentCultureIgnoreCase);
        }

        void ApplyAllMonths()
        {
            if (_policy == null)
                return;
            _optionGuard = true;
            _policy.SelectAllMonths();
            _optionGuard = false;
            RememberChoices();
            DependencyObject root = ActiveViewControl as DependencyObject;
            if (root == null)
                return;
            MonthOptionMark.Later(root, () => PushMonthChecks(root));
        }

        void PushMonthChecks(DependencyObject root)
        {
            RepOps months = _policy?.FindOption(BudgetReportRunPolicy.MonthGroup);
            if (months?.Items == null || months.Items.Count == 0)
                return;
            List<object> all = months.Items.Cast<object>().ToList();
            _optionGuard = true;
            months.selindex = -1;
            months.selectedItem = all;
            _optionGuard = false;
            RememberChoices();
            MonthOptionMark.Push(root, months, all);
        }

        void SyncYearFromPolicy()
        {
            if (_policy == null)
                return;
            int year = _policy.ReadInt(BudgetReportRunPolicy.YearOption, Year);
            if (year == Year)
                return;
            _optionGuard = true;
            Year = year;
            _optionGuard = false;
        }

        void ApplyHeaderDefaultsToPolicy()
        {
            if (_policy == null || !BudgetReportSeed.TableExists())
                return;
            DataTable t = BudgetDb.Query("Hdr", @"
SELECT TOP 1 ISNULL(ShowAccount,1) ShowAccount, ISNULL(ShowCostCenter,1) ShowCostCenter, ISNULL(GroupByReportCard,0) GroupByReportCard
FROM Erp_BudgetReport WITH (NOLOCK)
WHERE CompanyId=@C AND ReportCode=@Code AND ISNULL(IsDeleted,0)=0",
                BudgetDb.Args("C", BudgetDb.CompanyId, "Code", ReportCode));
            if (t.Rows.Count == 0)
                return;
            _optionGuard = true;
            RepOps account = _policy.FindOption(BudgetReportRunPolicy.ShowAccountOption);
            if (account != null)
                account.IsChecked = Convert.ToBoolean(t.Rows[0]["ShowAccount"]);
            RepOps cost = _policy.FindOption(BudgetReportRunPolicy.ShowCostCenterOption);
            if (cost != null)
                cost.IsChecked = Convert.ToBoolean(t.Rows[0]["ShowCostCenter"]);
            RepOps group = _policy.FindOption(BudgetReportRunPolicy.GroupByOption);
            if (group != null)
                group.IsChecked = Convert.ToBoolean(t.Rows[0]["GroupByReportCard"]);
            _optionGuard = false;
        }

        void Rebuild(bool reloadFacts)
        {
            SyncYearFromPolicy();
            bool includeActual = NeedsActual;
            if (reloadFacts)
            {
                ActualSnapshot.ResetAsk();
                ActualSnapshot.Forget(BudgetDb.CompanyId, Year);
            }
            if (includeActual && RequiresLiveActual && !ActualSnapshot.Ensure(BudgetDb.CompanyId, Year))
            {
                _cached = null;
                _hasActual = false;
                StatusText = SLanguage.GetString(ActualSnapshot.GateText);
                _result = BudgetReportOptionGrid.Build(null, CurrentState());
                RefreshActualStamp();
                Present();
                return;
            }
            BudgetReportRunResult result = CustomReport(includeActual);
            if (result == null && !UseDefinedLines)
                result = CoverReport(includeActual);
            if (result == null && !UseDefinedLines)
                result = DetailReport(includeActual);
            if (result == null)
            {
                result = BudgetReportEngine.Run(new BudgetReportRunOptions
                {
                    CompanyId = BudgetDb.CompanyId,
                    Year = Year,
                    ReportCode = ReportCode,
                    ShowAccount = IsGenel ? ShowAccount : (bool?)null,
                    ShowCostCenter = IsGenel ? ShowCostCenter : (bool?)null,
                    GroupByReportCard = IsGenel ? GroupByReportCard : (bool?)null,
                    IncludeActual = includeActual,
                    Reload = reloadFacts
                });
            }

            if (!string.IsNullOrEmpty(result.Error))
            {
                _cached = null;
                _hasActual = false;
                StatusText = result.Error;
                _result = BudgetReportOptionGrid.Build(null, CurrentState());
            }
            else
            {
                Shape(result);
                _cached = result;
                _hasActual = includeActual && ClosedSideReady;
            }
            OnPropertyChanged(nameof(ReportBanner));
            RefreshActualStamp();
            Present();
        }

        void RefreshActualStamp()
        {
            try
            {
                DateTime? at = ActualSnapshot.ReadAt(BudgetDb.CompanyId, Year);
                ActualReadText = at.HasValue
                    ? at.Value.ToString("dd.MM.yyyy HH:mm", BudgetManagementConsts.Turkish)
                    : "—";
            }
            catch (Exception ex)
            {
                ActualReadText = "—";
                if (string.IsNullOrEmpty(ActualSnapshot.LastError))
                    StatusText = SLanguage.GetString(ActualSnapshot.ReadFailText) + " " + ex.Message;
            }
        }

        /// <summary>Tarih alanına basılınca seçilen yılın fiili kümesi silinip yeniden yazılır.</summary>
        void RefreshActual()
        {
            if (!ShowLiveActualStamp)
                return;
            if (!CanUpdateActual)
            {
                Warn(SLanguage.GetString("Fiili veri güncelleme yetkisi yok."));
                return;
            }
            string ask = string.Format(CultureInfo.InvariantCulture, SLanguage.GetString("{0} yılı fiili verisi silinip yeniden yazılacak. Devam edilsin mi?"), Year);
            if (!Confirm(ask))
                return;
            string error = ActualValueStore.Take(BudgetDb.CompanyId, Year, BudgetDb.UserId);
            ActualSnapshot.Forget(BudgetDb.CompanyId, Year);
            if (!string.IsNullOrEmpty(error))
            {
                Warn(error);
                RefreshActualStamp();
                return;
            }
            Info(SLanguage.GetString("Fiili veri yazıldı."));
            Rebuild(true);
        }

        /// <summary>Çalışan satır listesini ekrana gelmeden daraltır.</summary>
        protected virtual void Shape(BudgetReportRunResult result)
        {
        }

        BudgetReportRunResult CoverReport(bool includeActual)
        {
            if (!string.Equals(ReportCode, EstimatedBudgetService.CoverCode, StringComparison.OrdinalIgnoreCase))
                return null;
            BudgetReportRunResult result = new BudgetReportRunResult();
            try
            {
                result.Rows.AddRange(BudgetDetailEngine.CoverRows(BudgetDb.CompanyId, Year, includeActual));
            }
            catch (Exception ex)
            {
                result.Error = ex.Message;
            }
            return result;
        }

        BudgetReportRunResult DetailReport(bool includeActual)
        {
            if (!string.Equals(ReportCode, EstimatedBudgetService.Code, StringComparison.OrdinalIgnoreCase))
                return null;
            BudgetReportRunResult result = new BudgetReportRunResult();
            try
            {
                result.Rows.AddRange(BudgetDetailEngine.ReportRows(BudgetDb.CompanyId, Year, includeActual, null));
            }
            catch (Exception ex)
            {
                result.Error = ex.Message;
            }
            return result;
        }

        string EmptyStatus()
        {
            if (string.Equals(ReportCode, EstimatedBudgetService.Code, StringComparison.OrdinalIgnoreCase)
                || string.Equals(ReportCode, EstimatedBudgetService.CoverCode, StringComparison.OrdinalIgnoreCase))
                return SLanguage.GetString("Gösterilecek satır yok.");
            return SLanguage.GetString("Gösterilecek satır yok. Rapor tanımında satır olmalı: ") + ReportCode;
        }

        void Present()
        {
            if (_cached == null)
            {
                if (_result == null)
                    _result = BudgetReportOptionGrid.Build(null, CurrentState());
            }
            else
            {
                _result = BudgetReportOptionGrid.Build(_cached.Rows, CurrentState());
                StatusText = _result.Rows.Count == 0
                    ? EmptyStatus()
                    : SLanguage.GetString("Satır: ") + _result.Rows.Count + " — " + Year;
                if (!string.IsNullOrEmpty(ExtraStatus))
                    StatusText = StatusText + " — " + ExtraStatus;
            }

            ApplyColumns();
            DressReportGrid();
            StackValueHeaders(FCtrl<LiveGridControl>(GridName));
            ResultView = _result.DefaultView;
            OnPropertyChanged(nameof(ResultView));
            OnPropertyChanged(nameof(ReportBanner));
            RefreshGrid(GridName);
        }

        void PrepareGridIdentity(FrameworkElement root)
        {
            if (string.IsNullOrEmpty(GridTableName))
                return;
            LiveGridControl grid = root?.FindName(GridName) as LiveGridControl;
            if (grid == null)
                grid = FCtrl<LiveGridControl>(GridName);
            if (grid == null)
                return;
            grid.TableName = GridTableName;
            if (!string.IsNullOrEmpty(GridLayoutVersion))
                grid.LayoutVersion = GridLayoutVersion;
        }

        BudgetReportOptionState CurrentState()
        {
            bool bakiyeli = HideUnbudgeted;
            return new BudgetReportOptionState
            {
                ValueMode = ValueMode,
                HideUnbudgeted = bakiyeli,
                HideQuietRows = bakiyeli,
                Period = Period,
                MonthSelected = _policy?.ReadMonths() ?? AllMonthsSelected(),
                HasActual = _hasActual,
                ShowCostCenter = _cached == null || _cached.ShowCostCenter,
                OnlyDifferences = _policy != null && _policy.DifferentRowsOnly,
                ShowShare = ShowShareColumn
            };
        }

        void RememberChoices()
        {
            if (_policy == null)
                return;
            _policy.VisitAllOptions(ops =>
            {
                if (ops == null)
                    return;
                _choiceStamp[ops.Name ?? string.Empty] = _policy.ChoiceStamp(ops);
            });
        }

        bool SameChoice(RepOps ops)
        {
            if (_policy == null || ops == null)
                return false;
            string name = ops.Name ?? string.Empty;
            string stamp = _policy.ChoiceStamp(ops);
            if (_choiceStamp.TryGetValue(name, out string previous) && previous == stamp)
                return true;
            _choiceStamp[name] = stamp;
            return false;
        }

        static bool[] AllMonthsSelected()
        {
            bool[] selected = new bool[13];
            for (int m = 1; m <= 12; m++)
                selected[m] = true;
            return selected;
        }

        public string ReportBanner
        {
            get
            {
                bool cover = string.Equals(ReportCode, EstimatedBudgetService.CoverCode, StringComparison.OrdinalIgnoreCase);
                bool budget = string.Equals(ReportCode, EstimatedBudgetService.Code, StringComparison.OrdinalIgnoreCase);
                if (!cover && !budget && string.IsNullOrEmpty(BannerHeading))
                    return string.Empty;
                string heading = string.IsNullOrEmpty(BannerHeading)
                    ? (cover ? "BÜTÇE KAPAK" : "BÜTÇE RAPORU")
                    : BannerHeading;
                string company = CompanyLabel();
                string line = string.IsNullOrEmpty(company)
                    ? Year + " " + heading
                    : Year + " " + company + " " + heading;
                if (ShowValueModeOnBanner)
                    line = line + " " + ValueModeCaption();
                return BudgetTitle.Words(line);
            }
        }

        string ValueModeCaption()
        {
            int mode = ValueMode;
            if (mode == 3)
                return "Fiili Değerler";
            if (mode == 2)
                return "Bütçe Değerler";
            return "Fiili - Bütçe";
        }

        static string CompanyLabel()
        {
            object company = BudgetDb.Session?.ActiveCompany;
            if (company == null)
                return string.Empty;
            System.Reflection.PropertyInfo property = company.GetType().GetProperty("CompanyName")
                ?? company.GetType().GetProperty("Name");
            return property?.GetValue(company) as string ?? string.Empty;
        }

        void DressReportGrid()
        {
            BudgetScreenGrid.Apply(FCtrl<LiveGridControl>(GridName), PaintColumnHeaders);
        }

        void ApplyColumns()
        {
            LiveGridControl grid = FCtrl<LiveGridControl>(GridName);
            if (grid == null)
                return;
            ApplyColumnVisibility(grid);
            grid.Dispatcher.BeginInvoke(new Action(() =>
            {
                ApplyColumnVisibility(grid);
                DressReportGrid();
                StackValueHeaders(grid);
            }), DispatcherPriority.ApplicationIdle);
        }

        string ActualCaption(string field, string caption)
        {
            int month;
            string word = string.IsNullOrWhiteSpace(ActualWord) ? "Fiili" : ActualWord;
            if (BudgetReportOptionGrid.TryMonth(field, 'A', out month))
                return StackValueType ? BudgetReportOptionGrid.MonthNames[month] + "\n" + word : BudgetReportOptionGrid.MonthNames[month];
            if (field == "ActualTotal")
                return StackValueType ? "Toplam\n" + word : "Toplam";
            return caption;
        }

        void StackValueHeaders(GridControl grid)
        {
            if (grid == null || !StackValueType)
                return;
            foreach (GridColumn column in grid.Columns)
            {
                string caption = column?.Header as string;
                if (string.IsNullOrEmpty(caption) || caption.IndexOf('\n') < 0)
                    continue;
                string[] lines = caption.Split('\n');
                if (lines.Length < 2)
                    continue;
                string xaml =
                    "<DataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\">" +
                    "<StackPanel MinHeight=\"36\" VerticalAlignment=\"Center\">" +
                    "<TextBlock Text=\"" + HeaderEscape(lines[0]) + "\" FontWeight=\"SemiBold\" TextAlignment=\"Center\" HorizontalAlignment=\"Center\"/>" +
                    "<TextBlock Text=\"" + HeaderEscape(lines[1]) + "\" TextAlignment=\"Center\" HorizontalAlignment=\"Center\"/>" +
                    "</StackPanel></DataTemplate>";
                column.HeaderTemplate = (DataTemplate)XamlReader.Parse(xaml);
            }
        }

        static string HeaderEscape(string text)
        {
            return (text ?? string.Empty).Replace("&", "&amp;").Replace("\"", "&quot;").Replace("<", "&lt;");
        }

        void ApplyColumnVisibility(LiveGridControl grid)
        {
            if (grid == null)
                return;
            HashSet<int> shown = new HashSet<int>(BudgetReportOptionGrid.ShownMonths(CurrentState()));
            bool paired = ValueMode == 1;
            bool budget = ValueMode != 3;
            bool actual = ValueMode != 2;
            bool diff = paired && ShowVariance;
            bool rate = paired && ShowRate;
            foreach (GridColumn column in grid.Columns)
            {
                if (column == null)
                    continue;
                string field = column.FieldName ?? string.Empty;
                column.HeaderTemplate = null;
                string caption = BudgetReportOptionGrid.Caption(field, ValueMode, Period, BudgetWord, ActualWord);
                if (BudgetCompare)
                    caption = CompareCaption(field, caption);
                else if (ActualValuesOnly)
                    caption = ActualCaption(field, caption);
                if (!string.IsNullOrEmpty(caption) && !string.Equals(caption, field, StringComparison.Ordinal))
                    column.Header = caption;

                int month;
                bool visible;
                if (BudgetReportOptionGrid.TryMonth(field, 'M', out month))
                    visible = budget && shown.Contains(month);
                else if (BudgetReportOptionGrid.TryMonth(field, 'A', out month))
                    visible = actual && shown.Contains(month);
                else if (BudgetReportOptionGrid.TryMonth(field, 'D', out month))
                    visible = diff && shown.Contains(month);
                else if (BudgetReportOptionGrid.TryMonth(field, 'S', out month))
                    visible = rate && shown.Contains(month);
                else if (field == "Total")
                    visible = budget;
                else if (field == "ActualTotal")
                    visible = actual;
                else if (field == "DiffTotal")
                    visible = diff;
                else if (field == "SapmaTotal")
                    visible = rate;
                else if (field == "SharePct")
                    visible = ShowShareColumn;
                else if (field.StartsWith("Q", StringComparison.Ordinal) || field.StartsWith("AQ", StringComparison.Ordinal))
                    visible = false;
                else if (ActualValuesOnly && field == "Sira")
                    visible = false;
                else if (ActualValuesOnly && field == "GroupCode")
                    visible = ShowGroupCode;
                else if (field == "Account")
                    visible = ShowAccountColumn;
                else if (field == "CostCenter")
                    visible = ShowCostCenterColumn;
                else
                    continue;
                column.Visible = visible;
            }
            PinIdentity(grid);
            OrderBudgetCompare(grid);
        }

        /// <summary>Karşılaştırmada ay kolonları Fiili, Bütçe, Fark, Oran sırasındadır. Toplamlar en sondadır.</summary>
        void OrderBudgetCompare(LiveGridControl grid)
        {
            if (!BudgetCompare || grid == null)
                return;
            var rest = new List<GridColumn>();
            int pinned = 0;
            foreach (GridColumn column in grid.Columns)
            {
                if (column == null || !column.Visible)
                    continue;
                if (column.Fixed == FixedStyle.Left)
                    pinned++;
                else
                    rest.Add(column);
            }
            rest.Sort((left, right) => CompareRank(left).CompareTo(CompareRank(right)));
            grid.Columns.BeginUpdate();
            try
            {
                int index = pinned;
                foreach (GridColumn column in rest)
                    column.VisibleIndex = index++;
            }
            finally
            {
                grid.Columns.EndUpdate();
            }
        }

        static int CompareRank(GridColumn column)
        {
            string field = column.FieldName ?? string.Empty;
            int month;
            if (BudgetReportOptionGrid.TryMonth(field, 'A', out month))
                return month * 10;
            if (BudgetReportOptionGrid.TryMonth(field, 'M', out month))
                return month * 10 + 1;
            if (BudgetReportOptionGrid.TryMonth(field, 'D', out month))
                return month * 10 + 2;
            if (BudgetReportOptionGrid.TryMonth(field, 'S', out month))
                return month * 10 + 3;
            if (field == "ActualTotal")
                return 1000;
            if (field == "Total")
                return 1001;
            if (field == "DiffTotal")
                return 1002;
            if (field == "SapmaTotal")
                return 1003;
            return 2000 + column.VisibleIndex;
        }

        static string CompareCaption(string field, string caption)
        {
            int month;
            if (BudgetReportOptionGrid.TryMonth(field, 'S', out month))
                return BudgetReportOptionGrid.MonthNames[month] + " Oran";
            if (field == "SapmaTotal")
                return "Toplam Oran";
            return caption;
        }

        /// <summary>Sıra, Ana Grup, Kalem, Masraf ve Hesap yatay kaydırmada solda kalır. Hesap Ocak ayının solundadır.</summary>
        static void PinIdentity(LiveGridControl grid)
        {
            var pinned = new List<GridColumn>();
            var rest = new List<GridColumn>();
            foreach (GridColumn column in grid.Columns)
            {
                if (column == null)
                    continue;
                string field = column.FieldName ?? string.Empty;
                bool identity = false;
                foreach (string name in PinnedFields)
                {
                    if (string.Equals(field, name, StringComparison.Ordinal))
                    {
                        identity = true;
                        break;
                    }
                }
                if (identity && column.Visible)
                    pinned.Add(column);
                else
                {
                    column.Fixed = FixedStyle.None;
                    if (column.Visible)
                        rest.Add(column);
                }
            }
            pinned.Sort((left, right) => Array.IndexOf(PinnedFields, left.FieldName).CompareTo(Array.IndexOf(PinnedFields, right.FieldName)));
            rest.Sort((left, right) => left.VisibleIndex.CompareTo(right.VisibleIndex));
            grid.Columns.BeginUpdate();
            try
            {
                int index = 0;
                foreach (GridColumn column in pinned)
                {
                    column.Fixed = FixedStyle.Left;
                    column.VisibleIndex = index++;
                }
                foreach (GridColumn column in rest)
                    column.VisibleIndex = index++;
            }
            finally
            {
                grid.Columns.EndUpdate();
            }
        }

        string ExcelFileName()
        {
            string name = ReportBanner;
            if (string.IsNullOrWhiteSpace(name))
                name = PmTitle;
            if (string.IsNullOrWhiteSpace(name))
                name = ReportCode + " " + Year;
            foreach (char invalid in Path.GetInvalidFileNameChars())
                name = name.Replace(invalid, ' ');
            name = name.Trim();
            return name + ".xlsx";
        }

        void ExportExcel()
        {
            if (_result == null || _result.Rows.Count == 0)
            {
                Warn(SLanguage.GetString("Aktarılacak veri yok."));
                return;
            }

            LiveGridControl grid = FCtrl<LiveGridControl>(GridName);
            List<GridColumn> columns = new List<GridColumn>();
            if (grid != null)
            {
                foreach (GridColumn column in grid.Columns)
                {
                    if (column != null && column.Visible && !BudgetGridTone.IsChromeColumn(column.FieldName))
                        columns.Add(column);
                }
                columns.Sort((left, right) => left.VisibleIndex.CompareTo(right.VisibleIndex));
            }
            if (columns.Count == 0)
            {
                Warn(SLanguage.GetString("Aktarılacak kolon yok."));
                return;
            }

            using (XLWorkbook wb = new XLWorkbook())
            {
                IXLWorksheet ws = wb.Worksheets.Add("Rapor");
                string title = ReportBanner;
                if (string.IsNullOrWhiteSpace(title))
                    title = string.IsNullOrWhiteSpace(PmTitle) ? ExcelFileName() : PmTitle;
                if (columns.Count > 1)
                    ws.Range(1, 1, 1, columns.Count).Merge();
                IXLCell titleCell = ws.Cell(1, 1);
                titleCell.Value = title;
                titleCell.Style.Font.Bold = true;
                titleCell.Style.Font.FontSize = 16;
                titleCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
                int headerRow = 2;
                for (int c = 0; c < columns.Count; c++)
                {
                    string caption = columns[c].Header as string;
                    if (string.IsNullOrEmpty(caption))
                        caption = BudgetReportOptionGrid.Caption(columns[c].FieldName, ValueMode, Period, BudgetWord, ActualWord);
                    ExcelWrite.Header(ws.Cell(headerRow, c + 1), (caption ?? string.Empty).Replace("\n", " "));
                }

                int r = headerRow + 1;
                foreach (DataRow row in _result.Rows)
                {
                    if (row.RowState == DataRowState.Deleted)
                        continue;
                    for (int c = 0; c < columns.Count; c++)
                    {
                        string field = columns[c].FieldName;
                        if (string.IsNullOrEmpty(field) || !row.Table.Columns.Contains(field))
                            continue;
                        object value = row[field];
                        IXLCell cell = ws.Cell(r, c + 1);
                        if (value is decimal number)
                        {
                            string format = row.Table.Columns.Contains(BudgetGridTone.FormatColumn)
                                ? BudgetDb.Str(row[BudgetGridTone.FormatColumn])
                                : "N2";
                            if (string.Equals(field, "SharePct", StringComparison.Ordinal))
                                format = BudgetGridTone.Percent;
                            cell.Value = number;
                            cell.Style.NumberFormat.Format = format == "N0" ? "#,##0" : format == "N3" ? "#,##0.000" : format == BudgetGridTone.Percent ? "0.00\"%\"" : "#,##0.00";
                            if (row.Table.Columns.Contains(BudgetGridTone.ToneColumn))
                                BudgetScreenGrid.PaintNegativeExcel(cell, BudgetDb.Str(row[BudgetGridTone.ToneColumn]), number);
                        }
                        else
                            ExcelWrite.Cell(cell, value, ExcelNumberKind.Text);
                    }
                    if (row.Table.Columns.Contains(BudgetGridTone.ToneColumn))
                        BudgetScreenGrid.PaintExcelRow(ws.Range(r, 1, r, columns.Count), BudgetDb.Str(row[BudgetGridTone.ToneColumn]));
                    r++;
                }
                ws.SheetView.FreezeRows(headerRow);
                ws.Columns().AdjustToContents();
                ExcelWrite.Open(wb, ExcelFileName());
            }
        }

        static string TitleFor(string code)
        {
            if (string.Equals(code, BudgetReportCodes.Icmal, StringComparison.OrdinalIgnoreCase))
                return SLanguage.GetString("Bütçe İcmal Raporu");
            if (string.Equals(code, BudgetReportCodes.Kapak, StringComparison.OrdinalIgnoreCase))
                return SLanguage.GetString("Bütçe Kapak Sunum Raporu");
            return SLanguage.GetString("Genel Gelir Gider Bütçe Raporu");
        }
    }

    public class BudgetReportGenelPM : BudgetReportRunPM
    {
        public BudgetReportGenelPM(IContainerExtension container) : base(container, BudgetReportCodes.Genel) { }
    }

    public class BudgetReportIcmalPM : BudgetReportRunPM
    {
        public BudgetReportIcmalPM(IContainerExtension container) : base(container, BudgetReportCodes.Icmal) { }
    }

    public class BudgetReportKapakPM : BudgetReportRunPM
    {
        public BudgetReportKapakPM(IContainerExtension container) : base(container, BudgetReportCodes.Kapak) { }
    }
}
