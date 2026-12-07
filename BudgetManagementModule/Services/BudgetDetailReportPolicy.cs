using System;
using BudgetManagementModule.Common;
using Prism.Ioc;
using Sentez.Common.Report;
using Sentez.Data.MetaData;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    /// <summary>Bütçe Detay Raporu. Liste Seçenekleri Bütçe Kapak kabuğundadır.</summary>
    public class BudgetDetailReportPolicy : BudgetOptionPolicy
    {
        public const string YearOption = "OptionsGroupYear";
        public const string ShapeOption = "OptionsGroupShape";
        public const string ValuesOption = "OptionsGroupValues";
        public const string PeriodOption = "OptionsGroupPeriod";
        public const string BalanceOption = "OptionsGroupBalance";
        public const string MonthGroup = "OptionsGroupMonths";

        readonly string _shape;

        public BudgetDetailReportPolicy(IContainerExtension container, string shape)
            : base(container)
        {
            _shape = shape == BudgetDetailEngine.ShapeCost || shape == BudgetDetailEngine.ShapeAccount
                ? shape
                : BudgetDetailEngine.ShapeGroup;
            Name = "BudgetDetailReportPolicy";
        }

        public override void LoadOptions()
        {
            base.LoadOptions();
            if (OptionsList != null)
            {
                for (int i = OptionsList.Count - 1; i >= 0; i--)
                {
                    if (string.Equals(OptionsList[i].Name, QuietRowOption, StringComparison.OrdinalIgnoreCase))
                        OptionsList.RemoveAt(i);
                }
            }

            AddYearList(YearOption, SLanguage.GetString("Yıl"), 2015, BudgetSettings.WorkingYear);

            RepOps shape = AddOptionGroup(ShapeOption, SLanguage.GetString("Raporlar"), false, EditorType.ComboBox);
            shape.AddItem(BudgetDetailEngine.ShapeGroup, SLanguage.GetString(BudgetDetailEngine.ShapeGroup));
            shape.AddItem(BudgetDetailEngine.ShapeCost, SLanguage.GetString(BudgetDetailEngine.ShapeCost));
            shape.AddItem(BudgetDetailEngine.ShapeAccount, SLanguage.GetString(BudgetDetailEngine.ShapeAccount));
            shape.SelItem(SelectedShape());

            RepOps values = AddOptionGroup(ValuesOption, SLanguage.GetString("Değerler"), false, EditorType.ComboBox);
            values.AddItem(BudgetDetailEngine.ViewActual, SLanguage.GetString("Fiili"));
            values.AddItem(BudgetDetailEngine.ViewBudget, SLanguage.GetString("Bütçe"));
            values.AddItem(BudgetDetailEngine.ViewBoth, SLanguage.GetString("Bütçe Fiili Karşılaştırma"));
            values.SelItem(BudgetDetailEngine.ViewActual);

            RepOps period = AddOptionGroup(PeriodOption, SLanguage.GetString("Dönem"), false, EditorType.ComboBox);
            period.AddItem("Aylık", SLanguage.GetString("Aylık"));
            period.AddItem("Yıllık", SLanguage.GetString("Yıllık"));
            period.AddItem("Dönemsel", SLanguage.GetString("Dönemsel"));
            period.SelItem("Aylık");

            AddMonthChecks(MonthGroup);

            RepOps balance = AddOptionGroup(BalanceOption, SLanguage.GetString("Bakiye"), false, EditorType.ComboBox);
            balance.AddItem("Bakiyeli", SLanguage.GetString("Bakiyeli"));
            balance.AddItem("Hepsi", SLanguage.GetString("Hepsi"));
            balance.SelItem("Bakiyeli");
        }

        string SelectedShape()
        {
            return _shape == BudgetDetailEngine.ShapeCost || _shape == BudgetDetailEngine.ShapeAccount
                ? _shape
                : BudgetDetailEngine.ShapeGroup;
        }

        public int[] ReadMonths()
        {
            return ReadMonthNumbers(true);
        }
    }
}
