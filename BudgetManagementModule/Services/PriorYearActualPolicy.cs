using BudgetManagementModule.Common;
using Prism.Ioc;
using Sentez.Common.Report;
using Sentez.Data.MetaData;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    /// <summary>Geçmiş yıl fiili karşılaştırması. Liste seçenekleri Karşılaştırma Sonuçları düzenindedir.</summary>
    public sealed class PriorYearActualPolicy : YearComparePolicy
    {
        public const string RowShapeOption = "OptionsGroupShape";

        public PriorYearActualPolicy(IContainerExtension container)
            : base(container)
        {
            Name = "PriorYearActualPolicy";
        }

        public override void LoadOptions()
        {
            base.LoadOptions();

            RepOps year = FindOption(YearOption);
            if (year != null)
                year.Caption = SLanguage.GetString("Fiili Yıl");

            RepOps values = FindOption(ValueChoiceOption);
            if (values != null)
                values.Caption = SLanguage.GetString("Yıl Değer Renk Seçenekleri");

            RepOps diff = FindOption(DiffOption);
            if (diff != null)
                diff.SelItem(1);
            RepOps rate = FindOption(RateOption);
            if (rate != null)
                rate.SelItem(1);

            RepOps shape = AddOptionGroup(RowShapeOption, SLanguage.GetString("Satır"), false, EditorType.ComboBox);
            shape.AddItem(MonthlyBudgetActualEngine.ShapeGroup, SLanguage.GetString(MonthlyBudgetActualEngine.ShapeGroup));
            shape.AddItem(MonthlyBudgetActualEngine.ShapeCost, SLanguage.GetString(MonthlyBudgetActualEngine.ShapeCost));
            shape.AddItem(MonthlyBudgetActualEngine.ShapeAccount, SLanguage.GetString(MonthlyBudgetActualEngine.ShapeAccount));
            shape.SelItem(MonthlyBudgetActualEngine.ShapeGroup);
        }
    }
}
