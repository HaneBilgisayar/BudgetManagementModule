using System.Collections.Generic;
using BudgetManagementModule.Services;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Satış kategori (irsaliye). Ekran ve hesap satış tonajın aynısıdır. Satır kategoridir.</summary>
    public sealed class SalesCategoryPM : SalesTonnagePM
    {
        public SalesCategoryPM(IContainerExtension container)
            : base(container)
        {
        }

        public override string Banner => ShapeBanner();

        protected override string ReportTitle => SalesCategoryEngine.Menu;

        protected override string ExcelSheet => "Satış kategori";

        protected override string DialogTitle => SalesCategoryEngine.Menu;

        protected override string BudgetQtyNote => "Karşılaştırma yılı irsaliye kilosu";

        protected override string ActualQtyNote => "Seçilen yıl irsaliye kilosu";

        protected override string BudgetAmtNote => "Karşılaştırma yılı irsaliye tutarı";

        protected override string ActualAmtNote => "Seçilen yıl irsaliye tutarı";

        protected override string ShapeDetail => SalesCategoryEngine.ShapeDetail;

        protected override string ShapeRollup => SalesCategoryEngine.ShapeRollup;

        protected override SalesTonnagePolicy CreatePolicy()
        {
            return new SalesCategoryPolicy(_container);
        }

        protected override void OnYearPicked()
        {
            Load();
        }

        protected override bool ReloadsFacts(string optionName)
        {
            return string.Equals(optionName, SalesTonnagePolicy.CompareYearOption, System.StringComparison.OrdinalIgnoreCase);
        }

        protected override List<SalesTonnageEngine.Fact> ReadFacts(int companyId, int year)
        {
            int compare = _policy == null ? year - 1 : _policy.ReadInt(SalesTonnagePolicy.CompareYearOption, year - 1);
            return SalesCategoryEngine.Load(companyId, year, compare);
        }

        protected override SalesTonnageEngine.Options FinishOptions(SalesTonnageEngine.Options options)
        {
            SalesTonnageEngine.Labels labels = SalesTonnageEngine.Labels.Category;
            int year = Year;
            int compare = _policy == null ? year - 1 : _policy.ReadInt(SalesTonnagePolicy.CompareYearOption, year - 1);
            labels.LeftCaption = compare.ToString(System.Globalization.CultureInfo.InvariantCulture) + " Fiili";
            labels.RightCaption = year.ToString(System.Globalization.CultureInfo.InvariantCulture) + " Fiili";
            options.ByAccount = true;
            options.ShowContractDates = false;
            options.Labels = labels;
            return options;
        }

        protected override string HelpText =>
            "Kategori ve cari hesap\r\n\r\n" +
            "Giriş\r\n\r\n" +
            "Satır bir kategori ve bir cari hesaptır. Sıradan sonra cari hesap kodu ve adı gelir. Soldaki sütun karşılaştırma yılının irsaliye fiilisidir. Sağdaki sütun seçilen yılın irsaliye fiilisidir. Fark, seçilen yıldan karşılaştırma yılını çıkarır.\r\n\r\n" +
            "Dönem\r\n\r\n" +
            "Aylık görünüm on iki ayı açar. Yıllık görünüm toplamı verir. Kategorisi boş satır Kategorisiz, carisi boş satır Carisiz adıyla durur. İki yıl da onaylı irsaliye kümesinden okunur.";
    }
}
