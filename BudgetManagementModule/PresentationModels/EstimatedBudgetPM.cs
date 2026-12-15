using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;

namespace BudgetManagementModule.PresentationModels
{
    public class EstimatedBudgetPM : BudgetReportRunPM
    {
        bool _movementHook;

        public EstimatedBudgetPM(IContainerExtension container) : base(container, EstimatedBudgetService.Code) { }

        protected override int DefaultValueMode => 2;

        protected override bool KeepActual => false;

        protected override bool BudgetValuesOnly => true;

        public override bool ShowLiveActualStamp => false;

        public override void Init()
        {
            base.Init();
            PmTitle = Text("Bütçe Raporu");
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            if (_movementHook)
                return;
            LiveGridControl grid = FCtrl<LiveGridControl>("gridBudgetReportRun");
            if (grid == null)
                return;
            _movementHook = true;
            grid.MouseDoubleClick += OpenMovement;
        }

        /// <summary>Bütçe ay tutarına çift tıklama, satırın ana grup hareketini açar.</summary>
        void OpenMovement(object sender, MouseButtonEventArgs e)
        {
            LiveGridControl grid = sender as LiveGridControl;
            if (!(grid?.View is TableView view))
                return;
            TableViewHitInfo hit = view.CalcHitInfo(e.OriginalSource as DependencyObject);
            if (hit == null || !hit.InRowCell || hit.Column == null)
                return;
            string field = hit.Column.FieldName ?? "";
            int month;
            if (!BudgetReportOptionGrid.TryMonth(field, 'M', out month))
                return;
            DataRowView item = grid.GetRow(hit.RowHandle) as DataRowView;
            BudgetGroupMovementPM.Open(item?.Row, month, false, Year, Warn, Info);
        }
    }

    public class EstimatedBudgetCoverPM : BudgetReportRunPM
    {
        public EstimatedBudgetCoverPM(IContainerExtension container) : base(container, EstimatedBudgetService.CoverCode) { }

        protected override int DefaultValueMode => 1;

        protected override bool KeepActual => true;

        public override void Init()
        {
            base.Init();
            PmTitle = Text("Bütçe Kapak");
            string warn = UsedReportSeed.Ensure(BudgetDb.CompanyId, BudgetDb.UserId);
            if (!string.IsNullOrEmpty(warn))
                StatusText = warn;
        }
    }

    /// <summary>Bütçe Kapak satırları. Yalnız bütçe kolonları açılır.</summary>
    public class EstimatedForecastPM : BudgetReportRunPM
    {
        public EstimatedForecastPM(IContainerExtension container) : base(container, EstimatedBudgetService.CoverCode) { }

        protected override int DefaultValueMode => 2;

        protected override bool KeepActual => false;

        protected override bool BudgetValuesOnly => true;

        protected override string BannerHeading => "TAHMİNİ BÜTÇE";

        public override void Init()
        {
            base.Init();
            PmTitle = Text("Tahmini Bütçe Raporu");
            string warn = UsedReportSeed.Ensure(BudgetDb.CompanyId, BudgetDb.UserId);
            if (!string.IsNullOrEmpty(warn))
                StatusText = warn;
        }
    }

    /// <summary>
    /// Bütçe Raporu gider kalemleri. Yıkama deterjandan kur farkına kadar olan satırlar ve gider toplamı.
    /// Gider toplamı bu satırların bakiyesidir. Başta yıkama kg ve kur, ardından GL grupları, gelir toplamı, kg ve döviz gelir satırları, GD grupları ve GD toplamı durur.
    /// Listenin sonunda Bütçe Raporunun alt toplamları durur. Kolonlar gerçekleşen aydır.
    /// </summary>
    public class ActualIcmalPM : BudgetReportRunPM
    {
        static readonly string[] Lines =
        {
            "YIKAMA_DET", "KURU_DET", "AMBALAJ", "KAZAN_KIM", "SU_KIMYA", "TUZ", "ARITMA_KIM", "SU", "ATIK_SU",
            "MAAS", "YEMEK_GID", "SERVIS", "IKRAMIYE", "PER_DIGER",
            "ELEKTRIK", "GAZ", "ARITMA_ELK", "SU_MAL", "KAZAN_ELK", "NAKLIYE",
            "HABERLESME", "BURO", "BAKIM", "MALZEME", "SIGORTA", "KIRALAMA",
            "SEYAHAT", "YIYECEK", "TEMSIL", "ARAC", "BILGI", "REKLAM", "CESITLI", "DISARIDA", "VERGI", "KKEG",
            "AMORTISMAN", "FINANS", "KUR_FARK", "GIDER_TOP"
        };

        public ActualIcmalPM(IContainerExtension container) : base(container, EstimatedBudgetService.Code) { }

        protected override string PolicyCode => "fiiliicmal";

        protected override int DefaultValueMode => 3;

        protected override bool KeepActual => true;

        protected override bool ActualValuesOnly => true;

        protected override bool ShowGroupCode => true;

        protected override bool UseDefinedLines => true;

        protected override string BannerHeading => GroupReport ? "FİİLİ İCMAL — ANA GRUP" : "FİİLİ İCMAL";

        protected override bool StackValueType => true;

        protected override string GridTableName => "ActualIcmalResult";

        protected override string GridLayoutVersion => "FiiliHeader1";

        protected override string ExtraStatus => GroupReport
            ? "Gider grupları ve giderler toplamı, Bütçe Detay Raporu fiili tutarıdır. Alt toplamlar, Bütçe Raporunun son satırlarıdır."
            : "Alt toplamlar, Bütçe Raporunun son satırlarıdır.";

        bool _groupsReady;

        bool GroupReport => string.Equals(
            _policy?.ReadString(BudgetReportRunPolicy.ReportShapeOption, BudgetReportRunPolicy.ShapeItems),
            BudgetReportRunPolicy.ShapeGroup,
            StringComparison.OrdinalIgnoreCase);

        protected override BudgetReportRunResult CustomReport(bool includeActual)
        {
            _groupsReady = false;
            if (!GroupReport || !includeActual)
                return null;
            BudgetReportRunResult result = new BudgetReportRunResult();
            try
            {
                ShapeGroups(result);
                _groupsReady = string.IsNullOrEmpty(result.Error);
            }
            catch (Exception ex)
            {
                result.Error = ex.Message;
            }
            return result;
        }

        public override void Init()
        {
            base.Init();
            PmTitle = Text("Fiili İcmal Raporu");
            string warn = UsedReportSeed.Ensure(BudgetDb.CompanyId, BudgetDb.UserId);
            if (!string.IsNullOrEmpty(warn))
                StatusText = warn;
        }

        protected override void CustomizePolicy()
        {
            _policy?.AddReportShape();
        }

        protected override void Shape(BudgetReportRunResult result)
        {
            if (result == null)
                return;
            if (_groupsReady)
            {
                _groupsReady = false;
                return;
            }
            if (GroupReport)
            {
                ShapeGroups(result);
                return;
            }
            List<BudgetReportResultRow> rows = BudgetDetailEngine.GlGdRows(BudgetDb.CompanyId, Year, true);
            foreach (string code in Lines)
            {
                foreach (BudgetReportResultRow row in result.Rows)
                {
                    if (string.Equals(row.LineCode, code, StringComparison.OrdinalIgnoreCase))
                        rows.Add(row);
                }
            }
            FootExpenseTotal(rows);
            rows.AddRange(BudgetDetailEngine.FooterRows(BudgetDb.CompanyId, Year, true));
            result.Rows.Clear();
            int sira = 0;
            foreach (BudgetReportResultRow row in rows)
            {
                sira++;
                row.Sira = sira;
                row.Marker = sira.ToString(CultureInfo.InvariantCulture);
                result.Rows.Add(row);
            }
        }

        /// <summary>Ana grup, Bütçe Detay Raporunun GÇ satırı ve giderler toplamıdır.</summary>
        void ShapeGroups(BudgetReportRunResult result)
        {
            List<BudgetReportResultRow> rows = BudgetDetailEngine.GlGdRows(BudgetDb.CompanyId, Year, true);
            rows.AddRange(BudgetDetailEngine.ExpenseGroupRows(BudgetDb.CompanyId, Year, true));
            rows.AddRange(BudgetDetailEngine.FooterRows(BudgetDb.CompanyId, Year, true));
            result.Rows.Clear();
            int sira = 0;
            foreach (BudgetReportResultRow row in rows)
            {
                sira++;
                row.Sira = sira;
                row.Marker = sira.ToString(CultureInfo.InvariantCulture);
                result.Rows.Add(row);
            }
        }

        /// <summary>
        /// Son satır, listedeki gider kalemlerinin bakiyesidir.
        /// İade, iskonto ve satılan malın maliyeti GD toplamında durur; buraya ikinci kez girmez.
        /// </summary>
        static void FootExpenseTotal(List<BudgetReportResultRow> rows)
        {
            if (rows == null || rows.Count == 0)
                return;
            BudgetReportResultRow total = rows[rows.Count - 1];
            if (total == null || !string.Equals(total.LineCode, "GIDER_TOP", StringComparison.OrdinalIgnoreCase))
                return;
            if (string.Equals(total.MainGroupCode, "GDTOP", StringComparison.OrdinalIgnoreCase))
                return;

            decimal[] budget = new decimal[13];
            decimal[] actual = new decimal[13];
            foreach (BudgetReportResultRow row in rows)
            {
                if (row == null || ReferenceEquals(row, total) || !IsExpenseLine(row.LineCode))
                    continue;
                for (int month = 1; month <= 12; month++)
                {
                    budget[month] += row.Months[month];
                    actual[month] += row.ActualMonths[month];
                }
            }

            decimal budgetYear = 0m;
            decimal actualYear = 0m;
            for (int month = 1; month <= 12; month++)
            {
                total.Months[month] = budget[month];
                total.ActualMonths[month] = actual[month];
                budgetYear += budget[month];
                actualYear += actual[month];
            }
            total.YearValue = budgetYear;
            total.ActualYear = actualYear;
        }

        static bool IsExpenseLine(string code)
        {
            if (string.IsNullOrEmpty(code) || code.Equals("GIDER_TOP", StringComparison.OrdinalIgnoreCase))
                return false;
            foreach (string line in Lines)
            {
                if (line.Equals(code, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
    }
}
