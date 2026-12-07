using System;
using BudgetManagementModule.Common;
using Prism.Ioc;
using Sentez.Common.Report;
using Sentez.Data.MetaData;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    /// <summary>Gelir Tablosu Bütçe Fiili. Liste Seçenekleri Bütçe Kapak kabuğundadır.</summary>
    public class RevenueBudgetActualPolicy : BudgetOptionPolicy
    {
        public const string YearOption = "OptionsGroupYear";
        public const string PeriodOption = "OptionsGroupPeriod";
        public const string MonthGroup = "OptionsGroupMonths";
        public const string HideOption = "OptionsGroupHideIdle";
        public const string LayoutOption = "OptionsGroupLayout";

        public RevenueBudgetActualPolicy(IContainerExtension container)
            : base(container)
        {
            Name = "RevenueBudgetActualPolicy";
        }

        public override void LoadOptions()
        {
            base.LoadOptions();

            AddYearList(YearOption, SLanguage.GetString("Yıl"), DateTime.Today.Year - 5, BudgetSettings.WorkingYear);

            RepOps period = AddOptionGroup(PeriodOption, SLanguage.GetString("Dönem"), false, EditorType.ComboBox);
            period.AddItem("Yıllık", SLanguage.GetString("Yıllık"));
            period.AddItem("Aylık", SLanguage.GetString("Aylık"));
            period.AddItem("Dönemsel", SLanguage.GetString("Dönemsel"));
            period.SelItem("Yıllık");

            AddMonthChecks(MonthGroup);

            RepOps hide = AddOptionGroup(HideOption, SLanguage.GetString("Sıfır satırlar gelmesin"), false, EditorType.ComboBox);
            hide.AddItem(1, SLanguage.GetString("Evet"));
            hide.AddItem(0, SLanguage.GetString("Hayır"));
            hide.SelItem(1);

            RepOps layout = AddOptionGroup(LayoutOption, SLanguage.GetString("Gösterim"), false, EditorType.ComboBox);
            layout.AddItem(1, SLanguage.GetString("Bütçe Grup Bazında"));
            layout.AddItem(0, SLanguage.GetString("Hesap Kodu Bazında"));
            layout.SelItem(1);
        }

        public bool[] ReadMonths()
        {
            return ReadMonthFlags();
        }
    }
}
