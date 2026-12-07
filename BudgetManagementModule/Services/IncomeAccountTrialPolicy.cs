using BudgetManagementModule.Common;
using Prism.Ioc;
using Sentez.Common.Report;
using Sentez.Data.MetaData;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    /// <summary>Gelir Hesaplar Mizan. Liste Seçenekleri Bütçe Kapak kabuğundadır.</summary>
    public class IncomeAccountTrialPolicy : BudgetOptionPolicy
    {
        public const string YearOption = "OptionsGroupYear";
        public const string PeriodOption = "OptionsGroupPeriod";
        public const string MonthGroup = "OptionsGroupMonths";
        public const string BalanceOption = "OptionsGroupBalance";

        public IncomeAccountTrialPolicy(IContainerExtension container)
            : base(container)
        {
            Name = "IncomeAccountTrialPolicy";
        }

        public override void LoadOptions()
        {
            base.LoadOptions();

            AddYearList(YearOption, SLanguage.GetString("Yıl"), 2015, BudgetSettings.WorkingYear);

            RepOps period = AddOptionGroup(PeriodOption, SLanguage.GetString("Dönem"), false, EditorType.ComboBox);
            period.AddItem("Aylık", SLanguage.GetString("Aylık"));
            period.AddItem("Yıllık", SLanguage.GetString("Yıllık"));
            period.AddItem("Dönemsel", SLanguage.GetString("Dönemsel"));
            period.SelItem("Aylık");

            AddMonthChecks(MonthGroup);

            RepOps balance = AddOptionGroup(BalanceOption, SLanguage.GetString("Bakiye Türü"), false, EditorType.ComboBox);
            balance.AddItem("Bakiye Hesaplanmasın", SLanguage.GetString("Bakiye Hesaplanmasın"));
            balance.AddItem("Toplam Bakiye", SLanguage.GetString("Toplam Bakiye"));
            balance.AddItem("Aylık Bakiye", SLanguage.GetString("Aylık Bakiye"));
            balance.SelItem("Bakiye Hesaplanmasın");
        }

        public int[] ReadMonths()
        {
            return ReadMonthNumbers(true);
        }
    }
}
