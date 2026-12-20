using System.Windows;
using Prism.Ioc;
using Sentez.Common.Report;
using Sentez.Data.MetaData;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    /// <summary>Cari tonaj karşılaştırmasının Liste Seçenekleri. Aylar CheckListCombo'dur.</summary>
    public class CustomerTonnageComparePolicy : BudgetOptionPolicy
    {
        public const string PeriodOption = "OptionsGroupPeriod";
        public const string MonthGroup = "OptionsGroupMonths";
        public const string TonajOption = "OptionsGroupTonaj";
        public const string AmountOption = "OptionsGroupAmount";
        public const string PriceOption = "OptionsGroupPrice";
        public const string MatchedOption = "OptionsGroupMatched";
        public const string PriorOnlyOption = "OptionsGroupPriorOnly";
        public const string CurrentOnlyOption = "OptionsGroupCurrentOnly";
        public const string ReportStatusOption = "OptionsGroupReportStatus";

        public CustomerTonnageComparePolicy(IContainerExtension container)
            : base(container)
        {
            Name = "CustomerTonnageComparePolicy";
        }

        public override void LoadOptions()
        {
            base.LoadOptions();

            RepOps period = AddOptionGroup(PeriodOption, SLanguage.GetString("Dönem"), false, EditorType.ComboBox);
            period.AddItem("Yıllık", SLanguage.GetString("Yıllık"));
            period.AddItem("Aylık", SLanguage.GetString("Aylık"));
            period.AddItem("Dönemsel", SLanguage.GetString("Dönemsel"));
            period.SelItem("Aylık");

            AddMonthChecks(MonthGroup);

            RepOps status = AddOptionGroup(ReportStatusOption, SLanguage.GetString(AccountReportStatus.Caption), false, EditorType.ComboBox);
            status.AddItem(AccountReportStatus.All, SLanguage.GetString("Tümü"));
            status.AddItem(AccountReportStatus.Open, SLanguage.GetString(AccountReportStatus.OpenText));
            status.AddItem(AccountReportStatus.Ending, SLanguage.GetString(AccountReportStatus.EndingText));
            status.AddItem(AccountReportStatus.Ended, SLanguage.GetString(AccountReportStatus.EndedText));
            status.AddItem(AccountReportStatus.None, SLanguage.GetString(AccountReportStatus.NoneText));
            status.SelItem(AccountReportStatus.All);

            RepOps values = AddOptionGroup("OptionsGroupValues", SLanguage.GetString("Değerler"), true, EditorType.None);
            values.IsExpanded = true;
            YesNo(values, TonajOption, "Yıkama KG", 1);
            YesNo(values, AmountOption, "Tutar", 0);
            YesNo(values, PriceOption, "Fiyat", 0);

            RepOps accounts = AddOptionGroup("OptionsGroupAccounts", SLanguage.GetString("Cariler"), true, EditorType.CheckBox);
            accounts.IsChecked = true;
            accounts.AddOption(MatchedOption, SLanguage.GetString("İki yılda çalışanlar"), Visibility.Visible).IsChecked = true;
            accounts.AddOption(PriorOnlyOption, SLanguage.GetString("Önceki yıl var, bu yıl yok"), Visibility.Visible).IsChecked = true;
            accounts.AddOption(CurrentOnlyOption, SLanguage.GetString("Bu yıl var, önceki yıl yok"), Visibility.Visible).IsChecked = true;
        }

        static void YesNo(RepOps parent, string name, string caption, int selected)
        {
            RepOps ops = parent.AddOption(name, SLanguage.GetString(caption), Visibility.Visible, EditorType.ComboBox, null, null);
            ops.AddItem(1, SLanguage.GetString("Evet"));
            ops.AddItem(0, SLanguage.GetString("Hayır"));
            ops.SelItem(selected);
        }

        public bool[] ReadMonths()
        {
            return ReadMonthFlags();
        }
    }
}
