using System;
using BudgetManagementModule.Common;
using Prism.Ioc;
using Sentez.Common.Report;
using Sentez.Data.MetaData;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    /// <summary>Aylık Bütçe-Fiili Karşılaştırma. Liste Seçenekleri Bütçe Kapak kabuğundadır.</summary>
    public class MonthlyBudgetActualPolicy : BudgetOptionPolicy
    {
        public const string YearOption = "OptionsGroupYear";
        public const string MonthOption = "OptionsGroupMonth";
        public const string ShapeOption = "OptionsGroupShape";

        public MonthlyBudgetActualPolicy(IContainerExtension container)
            : base(container)
        {
            Name = "MonthlyBudgetActualPolicy";
        }

        public override void LoadOptions()
        {
            base.LoadOptions();

            AddYearList(YearOption, SLanguage.GetString("Yıl"), 2015, BudgetSettings.WorkingYear);

            RepOps months = AddOptionGroup(MonthOption, SLanguage.GetString("Ay"), false, EditorType.ComboBox);
            for (int month = 1; month <= 12; month++)
                months.AddItem(month, BudgetManagementConsts.MonthName(month));
            months.SelItem(DateTime.Today.Month);

            RepOps shape = AddOptionGroup(ShapeOption, SLanguage.GetString("Satır"), false, EditorType.ComboBox);
            shape.AddItem(MonthlyBudgetActualEngine.ShapeGroup, SLanguage.GetString(MonthlyBudgetActualEngine.ShapeGroup));
            shape.AddItem(MonthlyBudgetActualEngine.ShapeCost, SLanguage.GetString(MonthlyBudgetActualEngine.ShapeCost));
            shape.AddItem(MonthlyBudgetActualEngine.ShapeAccount, SLanguage.GetString(MonthlyBudgetActualEngine.ShapeAccount));
            shape.SelItem(MonthlyBudgetActualEngine.ShapeGroup);
        }
    }
}
