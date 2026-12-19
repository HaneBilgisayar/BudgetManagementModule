using Prism.Ioc;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    /// <summary>Satış Kategori (İrsaliye). Raporun altında karşılaştırma yılı durur.</summary>
    public class SalesCategoryPolicy : SalesTonnagePolicy
    {
        public SalesCategoryPolicy(IContainerExtension container)
            : base(container)
        {
            Name = "SalesCategoryPolicy";
        }

        protected override bool IncludeShapeOption => false;

        protected override bool IncludeLayoutOptions => false;

        protected override string DefaultPeriod => "Yıllık";

        protected override string DetailShape => SalesCategoryEngine.ShapeDetail;

        protected override string RollupShape => SalesCategoryEngine.ShapeRollup;

        protected override string ZeroLeftCaption => "Karşılaştırma yılı 0 gelmeyecek";

        protected override string ZeroRightCaption => "Seçilen yıl 0 gelmeyecek";

        protected override void AddAfterReport(int currentYear)
        {
            int compare = currentYear > 2000 ? currentYear - 1 : currentYear;
            AddYearList(CompareYearOption, SLanguage.GetString("Karşılaştırma Yılı"), 2015, compare);
        }
    }
}
