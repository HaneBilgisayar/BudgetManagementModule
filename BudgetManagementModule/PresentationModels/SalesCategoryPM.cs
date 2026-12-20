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
            "Satır bir kategori ve bir cari hesaptır. Sıradan sonra Sözleşme durumu, ardından cari hesap kodu ve adı gelir. Satırdaki Sözleşme durumu kutusu Sözleşmesi Devam Eden, Bu Dönem Aralığında Biten, Sözleşmesi Sona Eren veya Sözleşmesiz seçer. Seçimde sözleşme başlangıç ve bitiş tarihine bakılmaz. Seçilen değer cari karta yazılır ve sonraki açılışta aynı kalır. Liste seçeneklerindeki Sözleşme durumu kutusu bu dört durumdan birini seçer. Tümü bütün satırları bırakır. Soldaki sütun karşılaştırma yılının irsaliye fiilisidir. Sağdaki sütun seçilen yılın irsaliye fiilisidir. Fark, seçilen yıldan karşılaştırma yılını çıkarır.\r\n\r\n" +
            "Dönem\r\n\r\n" +
            "Aylık görünüm on iki ayı açar. Yıllık görünüm toplamı verir. Dönemselde işaretli aylar kolon olur. Dönemsel raporda sözleşme bitiş tarihi seçilen dönemin ilk gününden önceyse satır, karttaki duruma bakılmadan Sözleşmesi Sona Eren grubuna gelir. Satırlar Sözleşme durumuna göre gruplanır: Sözleşmesi Devam Eden, Bu Dönem Aralığında Biten, Sözleşmesi Sona Eren, Sözleşmesiz. Her grubun altında grup toplamı durur. Satırdaki durum değişince satır yeni grubuna geçer. Kategorisi boş satır Kategorisiz, carisi boş satır Carisiz adıyla durur. İki yıl da onaylı irsaliye kümesinden okunur.";
    }
}
