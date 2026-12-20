using System;
using System.Collections.Generic;
using System.Windows;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>
    /// Fiili Detay Raporu. Satır şekli Bütçe Detay Raporundaki üç Raporlar seçeneğidir.
    /// Bütçe Karşılaştırma Hayır iken kolonlar fiili aydır. Evet iken ay ve toplam fiili, bütçe, fark ve orandır.
    /// Fiili GÇ tutarı Bütçe Detay Raporunun imzalı tutarıdır.
    /// </summary>
    public class ActualIcmalPM : BudgetReportRunPM
    {
        public ActualIcmalPM(IContainerExtension container) : base(container, EstimatedBudgetService.Code) { }

        protected override string PolicyCode => "fiiliicmal";

        protected override int DefaultValueMode => 3;

        protected override bool KeepActual => true;

        protected override bool ActualValuesOnly => true;

        protected override bool BudgetCompare => (_policy?.ReadInt(BudgetReportRunPolicy.BudgetCompareOption, 0) ?? 0) == 1;

        protected override bool ShowGroupCode => true;

        protected override bool ShowCostCenterColumn => string.Equals(ReportShape, BudgetDetailEngine.ShapeCost, StringComparison.OrdinalIgnoreCase);

        protected override bool ShowAccountColumn => string.Equals(ReportShape, BudgetDetailEngine.ShapeAccount, StringComparison.OrdinalIgnoreCase);

        protected override string BannerHeading => "FİİLİ DETAY RAPORU — " + ReportShape.ToUpper(BudgetManagementConsts.Turkish);

        protected override string GridTableName => "ActualIcmalResult";

        protected override string GridLayoutVersion => "FiiliShape3";

        string ReportShape
        {
            get
            {
                string shape = _policy?.ReadString(BudgetReportRunPolicy.ReportShapeOption, BudgetDetailEngine.ShapeGroup);
                if (string.Equals(shape, BudgetDetailEngine.ShapeCost, StringComparison.OrdinalIgnoreCase))
                    return BudgetDetailEngine.ShapeCost;
                if (string.Equals(shape, BudgetDetailEngine.ShapeAccount, StringComparison.OrdinalIgnoreCase))
                    return BudgetDetailEngine.ShapeAccount;
                return BudgetDetailEngine.ShapeGroup;
            }
        }

        protected override BudgetReportRunResult CustomReport(bool includeActual)
        {
            BudgetReportRunResult result = new BudgetReportRunResult();
            try
            {
                List<BudgetReportResultRow> rows = BudgetDetailEngine.ShapeRows(BudgetDb.CompanyId, Year, includeActual, ReportShape);
                int sira = 0;
                foreach (BudgetReportResultRow row in rows)
                {
                    sira++;
                    row.Sira = sira;
                    row.Marker = sira.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    result.Rows.Add(row);
                }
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
            PmTitle = Text("Fiili Detay Raporu");
            string warn = UsedReportSeed.Ensure(BudgetDb.CompanyId, BudgetDb.UserId);
            if (!string.IsNullOrEmpty(warn))
                StatusText = warn;
        }

        protected override void CustomizePolicy()
        {
            _policy?.AddReportShape();
            _policy?.AddBudgetCompare();
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            LiveGridControl grid = FCtrl<LiveGridControl>("gridBudgetReportRun");
            BudgetAccountRowMenu.Attach(grid, new BudgetAccountRowMenu.Host
            {
                Year = () => Year,
                Period = () => Period,
                AccountCode = row => BudgetAccountRowMenu.Cell(row, "Account"),
                AccountName = row => BudgetAccountRowMenu.Cell(row, "Label"),
                SideOf = ActualMoveSide,
                Warn = Warn,
                Status = text => StatusText = text
            });
        }

        int ActualMoveSide(string field)
        {
            int month = BudgetAccountRowMenu.MonthOf(field);
            if (month == 0)
                return BudgetAccountRowMenu.SideNone;
            if (!BudgetCompare)
                return BudgetAccountRowMenu.SideActual;
            if (field.StartsWith("M", StringComparison.OrdinalIgnoreCase))
                return BudgetAccountRowMenu.SideBudget;
            if (field.StartsWith("D", StringComparison.OrdinalIgnoreCase) || field.StartsWith("S", StringComparison.OrdinalIgnoreCase))
                return BudgetAccountRowMenu.SideBoth;
            return BudgetAccountRowMenu.SideActual;
        }
    }
}
