using BudgetManagementModule.Common;
using Prism.Ioc;
using Sentez.Common.Report;
using Sentez.Data.MetaData;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    /// <summary>Ana Grup Geliri. Liste Seçenekleri Bütçe Kapak kabuğundadır.</summary>
    public class MainGroupRevenuePolicy : BudgetOptionPolicy
    {
        public const string YearOption = "OptionsGroupYear";
        public const string ValuesOption = "OptionsGroupValues";
        public const string ViewOption = "OptionsGroupView";
        public const string PeriodOption = "OptionsGroupPeriod";
        public const string MonthGroup = "OptionsGroupMonths";

        public MainGroupRevenuePolicy(IContainerExtension container)
            : base(container)
        {
            Name = "MainGroupRevenuePolicy";
        }

        public override void LoadOptions()
        {
            base.LoadOptions();

            AddYearList(YearOption, SLanguage.GetString("Yıl"), 2015, BudgetSettings.WorkingYear);

            RepOps values = AddOptionGroup(ValuesOption, SLanguage.GetString("Değerler"), false, EditorType.ComboBox);
            values.AddItem(MainGroupRevenueEngine.ValueActual, SLanguage.GetString(MainGroupRevenueEngine.ValueActual));
            values.AddItem(MainGroupRevenueEngine.ValueBudget, SLanguage.GetString(MainGroupRevenueEngine.ValueBudget));
            values.AddItem(MainGroupRevenueEngine.ValueCompare, SLanguage.GetString(MainGroupRevenueEngine.ValueCompare));
            values.SelItem(MainGroupRevenueEngine.ValueActual);

            RepOps view = AddOptionGroup(ViewOption, SLanguage.GetString("Görünüm"), false, EditorType.ComboBox);
            view.AddItem("Ana Grup", SLanguage.GetString("Ana Grup"));
            view.AddItem("Detay Hesap", SLanguage.GetString("Detay Hesap"));
            view.SelItem("Ana Grup");

            RepOps period = AddOptionGroup(PeriodOption, SLanguage.GetString("Dönem"), false, EditorType.ComboBox);
            period.AddItem("Aylık", SLanguage.GetString("Aylık"));
            period.AddItem("Yıllık", SLanguage.GetString("Yıllık"));
            period.AddItem("Dönemsel", SLanguage.GetString("Dönemsel"));
            period.SelItem("Aylık");

            AddMonthChecks(MonthGroup);
        }

        public int[] ReadMonths()
        {
            return ReadMonthNumbers(true);
        }
    }
}
