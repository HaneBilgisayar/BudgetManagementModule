using Prism.Ioc;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using Sentez.Localization;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>
    /// Bütçe Kapak kolon düzeni. Satır ve tutar, Kapak Rapor Alan Tanımından gelir.
    /// </summary>
    public class CoverFieldReportPM : BudgetReportRunPM
    {
        public CoverFieldReportPM(IContainerExtension container)
            : base(container, EstimatedBudgetService.CoverCode)
        {
        }

        protected override int DefaultValueMode => 3;

        protected override bool KeepActual => true;

        protected override bool RequiresLiveActual => false;

        protected override bool ShowValueModeOnBanner => true;

        protected override bool ShowShareColumn => true;

        protected override string PolicyCode => "CoverFieldReport";

        protected override string BannerHeading => "KAPAK RAPORU";

        protected override string GridTableName => "CoverFieldReport";

        protected override string GridLayoutVersion => "CoverShare1";

        protected override string ExtraStatus => SLanguage.GetString("Yalnızca parametrede seçilen kapak alanları gelir.");

        public override void Init()
        {
            base.Init();
            PmTitle = SLanguage.GetString("Kapak Raporu");
        }

        protected override void CustomizePolicy()
        {
            _policy?.FindOption(BudgetReportRunPolicy.HideUnbudgetedOption)?.SelItem(1);
        }

        protected override BudgetReportRunResult CustomReport(bool includeActual)
        {
            return CoverFieldReport.Run(BudgetDb.CompanyId, Year, includeActual);
        }
    }
}
