using Prism.Ioc;
using Sentez.Common.Report;
using Sentez.Data.MetaData;
using Sentez.Localization;

namespace BudgetManagementModule.Reports
{
    /// <summary>
    /// Yıllık Gider Karşılaştırma. Seçilen yılın 7’li gider fiilisi, karşılaştırma yılının fiilisi ile yan yana durur.
    /// Tutar borç eksi alacaktır. Bütçe grubu, masraf yeri ve hesap seçimine göre kolon ve satır kırılımı değişir.
    /// </summary>
    public class ExpenseAccountYearCompareRpr : IncomeAccountYearCompareRpr
    {
        public new const string ReportName = "ExpenseAccountYearCompareRpr";
        const string GroupOption = "OptionsGroup4";
        const string PlaceOption = "OptionsGroup5";
        const string AccountOption = "OptionsGroup6";

        public ExpenseAccountYearCompareRpr(IContainerExtension container)
            : base(container, ReportName, "Yıllık Gider Karşılaştırma Raporu")
        {
        }

        protected override string FactTableName => "#ExpenseYearFact";

        protected override string AccountFrom => "N'7'";

        protected override string AccountTo => "N'8'";

        protected override string AmountSql => "SUM(ISNULL(gli.Debit, 0) - ISNULL(gli.Credit, 0))";

        protected override bool ShowGroup => ReadInt(GroupOption, 1) != 0;

        protected override bool ShowCostCenter => ReadInt(PlaceOption, 1) != 0;

        protected override bool ShowAccount => ReadInt(AccountOption, 1) != 0;

        protected override void AddBreakdownOptions()
        {
            AddYesNo(GroupOption, "Bütçe Ana Grup");
            AddYesNo(PlaceOption, "Masraf Yeri");
            AddYesNo(AccountOption, "Hesap Kodu");
        }

        public override void LoadReportSubInformation()
        {
            base.LoadReportSubInformation();
            AddReportSubInformation(Caption("Bütçe Ana Grup") + " :", Caption(ShowGroup ? "Evet" : "Hayır"));
            AddReportSubInformation(Caption("Masraf Yeri") + " :", Caption(ShowCostCenter ? "Evet" : "Hayır"));
            AddReportSubInformation(Caption("Hesap Kodu") + " :", Caption(ShowAccount ? "Evet" : "Hayır"));
        }

        void AddYesNo(string name, string caption)
        {
            RepOps option = AddOptionGroup(name, SLanguage.GetString(caption), false, EditorType.ComboBox);
            option.AddItem(1, SLanguage.GetString("Evet"));
            option.AddItem(0, SLanguage.GetString("Hayır"));
            option.SelItem(1);
        }
    }
}
