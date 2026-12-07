using System;
using BudgetManagementModule.Common;
using Prism.Ioc;
using Sentez.Common.Report;
using Sentez.Data.MetaData;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    public class MonthlyIncomeStatementPolicy : BudgetOptionPolicy
    {
        public const string YearOption = "OptionsGroupYear";
        public const string ValuesOption = "OptionsGroupValues";
        public const string PeriodOption = "OptionsGroupPeriod";
        public const string MonthGroup = "OptionsGroupMonths";
        public const string IdleOption = "OptionsGroupIdle";

        public MonthlyIncomeStatementPolicy(IContainerExtension container)
            : base(container)
        {
            Name = "MonthlyIncomeStatementPolicy";
        }

        public override void LoadOptions()
        {
            base.LoadOptions();
            AddYearList(YearOption, SLanguage.GetString("Yıl"), DateTime.Today.Year - 5, BudgetSettings.WorkingYear);

            RepOps values = AddOptionGroup(ValuesOption, SLanguage.GetString("Veri Değerleri"), false, EditorType.ComboBox);
            values.AddItem("Fiili", SLanguage.GetString("Fiili Değerler"));
            values.AddItem("Bütçe", SLanguage.GetString("Bütçe Değerler"));
            values.AddItem("Bütçe / Fiili", SLanguage.GetString("Fiili - Bütçe"));
            values.SelItem("Bütçe / Fiili");

            RepOps period = AddOptionGroup(PeriodOption, SLanguage.GetString("Dönem"), false, EditorType.ComboBox);
            period.AddItem("Yıllık", SLanguage.GetString("Yıllık"));
            period.AddItem("Aylık", SLanguage.GetString("Aylık"));
            period.AddItem("Dönemsel", SLanguage.GetString("Dönemsel"));
            period.SelItem("Aylık");

            AddMonthChecks(MonthGroup);

            RepOps idle = AddOptionGroup(IdleOption, SLanguage.GetString("Hareketsiz Hesaplar Gösterilesin"), false, EditorType.ComboBox);
            idle.AddItem(1, SLanguage.GetString("Evet"));
            idle.AddItem(0, SLanguage.GetString("Hayır"));
            idle.SelItem(1);
        }

        public bool[] ReadMonths()
        {
            return ReadMonthFlags();
        }
    }
}
