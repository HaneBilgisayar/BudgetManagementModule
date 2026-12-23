using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using BudgetManagementModule.Common;
using Prism.Ioc;
using Sentez.Common;
using Sentez.Common.Report;
using Sentez.Data.MetaData;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    /// <summary>Karşılaştırma Sonuçları. Liste Seçenekleri bütün sekmelerde aynı kaynaktır.</summary>
    public class YearComparePolicy : BudgetOptionPolicy
    {
        public const string YearOption = "OptionsGroupYear";
        public const string CompareYearOption = "OptionsGroupCompareYear";
        public const string PeriodOption = "OptionsGroupPeriod";
        public const string MonthGroup = "OptionsGroupMonths";
        public const string ValueChoiceOption = "OptionsGroupValueChoice";
        public const string SelBudgetKey = "YB";
        public const string SelReelKey = "YR";
        public const string CmpBudgetKey = "CB";
        public const string CmpReelKey = "CR";
        public const string DiffOption = "OptionsGroupDiff";
        public const string RateOption = "OptionsGroupRate";
        public const string ShapeOption = "OptionsGroupChartShape";
        public const string TotalOption = "OptionsGroupChartTotal";

        public YearComparePolicy(IContainerExtension container)
            : base(container)
        {
            Name = "YearComparePolicy";
        }

        public RepOps MonthOption => MonthsOps;

        public RepOps ValueChoiceOps => FindOption(ValueChoiceOption);

        public override void LoadOptions()
        {
            base.LoadOptions();

            int current = BudgetSettings.WorkingYear;
            AddYearList(YearOption, SLanguage.GetString("Yıl"), DateTime.Today.Year - 5, current);

            int compare = current > 2000 ? current - 1 : current;
            AddYearList(CompareYearOption, SLanguage.GetString("Karşılaştırma Yılı"), DateTime.Today.Year - 5, compare);

            RepOps period = AddOptionGroup(PeriodOption, SLanguage.GetString("Dönem"), false, EditorType.ComboBox);
            period.AddItem("Aylık", SLanguage.GetString("Aylık"));
            period.AddItem("Dönemsel", SLanguage.GetString("Dönemsel"));
            period.AddItem("Yıllık", SLanguage.GetString("Yıllık"));
            period.SelItem("Aylık");

            AddMonthChecks(MonthGroup);

            RepOps values = AddOptionGroup(ValueChoiceOption, SLanguage.GetString("Yıl Veri Değerleri"), true, EditorType.CheckBox);
            values.AddOption(SelBudgetKey, Caption(SelBudgetKey, current, compare), Visibility.Visible).IsChecked = false;
            values.AddOption(SelReelKey, Caption(SelReelKey, current, compare), Visibility.Visible).IsChecked = true;
            values.AddOption(CmpBudgetKey, Caption(CmpBudgetKey, current, compare), Visibility.Visible).IsChecked = false;
            values.AddOption(CmpReelKey, Caption(CmpReelKey, current, compare), Visibility.Visible).IsChecked = true;

            RepOps diff = AddOptionGroup(DiffOption, SLanguage.GetString("Fark"), false, EditorType.ComboBox);
            diff.AddItem(1, SLanguage.GetString("Evet"));
            diff.AddItem(0, SLanguage.GetString("Hayır"));
            diff.SelItem(0);

            RepOps rate = AddOptionGroup(RateOption, SLanguage.GetString("Oran (%)"), false, EditorType.ComboBox);
            rate.AddItem(1, SLanguage.GetString("Evet"));
            rate.AddItem(0, SLanguage.GetString("Hayır"));
            rate.SelItem(0);
        }

        /// <summary>Yalnız grafik ekranı çağırır. Karşılaştırma listesine grafik türü eklemez.</summary>
        public void AddChartShape()
        {
            AddChartShape("Çizgi");
        }

        /// <summary>Grafik ekranı kendi ön değerini verir. Kayıtlı seçim durur.</summary>
        public void AddChartShape(string selected)
        {
            RepOps shape = FindOption(ShapeOption);
            bool created = shape == null;
            if (created)
                shape = AddOptionGroup(ShapeOption, SLanguage.GetString("Grafik Görseli"), false, EditorType.ComboBox);
            EnsureChartShapeItems(shape);
            if (created)
            {
                string pick = string.IsNullOrWhiteSpace(selected) ? "Çizgi" : selected.Trim();
                shape.SelItem(pick);
            }
        }

        static void EnsureChartShapeItems(RepOps shape)
        {
            if (shape == null)
                return;
            AddShapeItem(shape, "Çizgi");
            AddShapeItem(shape, "Bar");
            AddShapeItem(shape, "Nokta");
            AddShapeItem(shape, "Pasta");
            AddShapeItem(shape, "3D Pasta");
            AddShapeItem(shape, "3D Bar");
            AddShapeItem(shape, "3D Kolon");
            AddShapeItem(shape, "3D Piramit");
            AddShapeItem(shape, "İzometrik Bar");
        }

        static void AddShapeItem(RepOps shape, string key)
        {
            if (shape.Items != null)
            {
                foreach (object item in shape.Items)
                {
                    ObjPair pair = item as ObjPair;
                    string value = pair != null && pair.Value != null ? pair.Value.ToString() : item == null ? "" : item.ToString();
                    if (string.Equals(value, key, StringComparison.OrdinalIgnoreCase))
                        return;
                }
            }
            shape.AddItem(key, SLanguage.GetString(key));
        }

        /// <summary>Yalnız grafik ekranı. Toplam değerleri Evet/Hayır. Ön değer Hayır.</summary>
        public void AddChartTotal()
        {
            if (FindOption(TotalOption) != null)
                return;
            RepOps total = AddOptionGroup(TotalOption, SLanguage.GetString("Toplam değerleri"), false, EditorType.ComboBox);
            total.AddItem(1, SLanguage.GetString("Evet"));
            total.AddItem(0, SLanguage.GetString("Hayır"));
            total.SelItem(0);
        }

        public int[] ReadMonths()
        {
            return ReadMonthNumbers(false);
        }

        public static bool IsValueKey(string name)
        {
            return name == SelBudgetKey || name == SelReelKey || name == CmpBudgetKey || name == CmpReelKey;
        }

        /// <summary>Seçenek yazılarını Yıl ve Karşılaştırma Yılından kurar. İşaretler durur.</summary>
        public void RetitleValueChoices(int year, int compare)
        {
            bool rows = false;
            foreach (string key in ValueKeys())
            {
                RepOps row = FindOption(key);
                if (row == null)
                    continue;
                rows = true;
                string caption = Caption(key, year, compare);
                if (caption != null)
                    row.Caption = caption;
            }
            if (rows)
                return;
            RepOps ops = ValueChoiceOps;
            if (ops?.Items == null)
                return;
            foreach (object item in ops.Items)
            {
                if (!(item is ObjPair pair) || pair.Value == null)
                    continue;
                string caption = Caption(pair.Value.ToString(), year, compare);
                if (caption != null)
                    pair.Display = caption;
            }
        }

        public ValueSelection ReadValueSelection()
        {
            ValueSelection rows = ReadCheckedRows();
            if (rows != null)
                return rows;
            RepOps ops = ValueChoiceOps;
            if (ops == null)
                return ValueSelection.Reels();
            object raw = ops.selectedItem;
            IList list = raw as IList;
            if (list == null)
            {
                if (raw == null)
                    return ValueSelection.Reels();
                ValueSelection single = new ValueSelection();
                ApplyKey(single, raw is ObjPair pair ? pair.Value : raw);
                return single.Any ? single : ValueSelection.Reels();
            }
            ValueSelection choice = new ValueSelection();
            foreach (object item in list)
                ApplyKey(choice, item is ObjPair pair ? pair.Value : item);
            return choice;
        }

        public string Describe(ValueSelection choice, int year, int compare)
        {
            if (choice == null || !choice.Any)
                return "değer seçilmedi";
            List<string> parts = new List<string>();
            if (choice.SelBudget)
                parts.Add(Caption(SelBudgetKey, year, compare));
            if (choice.SelReel)
                parts.Add(Caption(SelReelKey, year, compare));
            if (choice.CmpBudget)
                parts.Add(Caption(CmpBudgetKey, year, compare));
            if (choice.CmpReel)
                parts.Add(Caption(CmpReelKey, year, compare));
            return string.Join(", ", parts);
        }

        public static string Caption(string key, int year, int compare)
        {
            string left = year.ToString(CultureInfo.InvariantCulture);
            string right = compare.ToString(CultureInfo.InvariantCulture);
            if (key == SelBudgetKey)
                return left + " Bütçe";
            if (key == SelReelKey)
                return left + " Reel";
            if (key == CmpBudgetKey)
                return right + " Bütçe";
            if (key == CmpReelKey)
                return right + " Reel";
            return null;
        }

        ValueSelection ReadCheckedRows()
        {
            bool found = false;
            ValueSelection choice = new ValueSelection();
            foreach (string key in ValueKeys())
            {
                RepOps row = FindOption(key);
                if (row == null)
                    continue;
                found = true;
                if (row.IsChecked == true)
                    ApplyKey(choice, key);
            }
            return found ? choice : null;
        }

        static string[] ValueKeys()
        {
            return new[] { SelBudgetKey, SelReelKey, CmpBudgetKey, CmpReelKey };
        }

        static void ApplyKey(ValueSelection choice, object value)
        {
            string key = value?.ToString() ?? string.Empty;
            if (key == SelBudgetKey)
                choice.SelBudget = true;
            else if (key == SelReelKey)
                choice.SelReel = true;
            else if (key == CmpBudgetKey)
                choice.CmpBudget = true;
            else if (key == CmpReelKey)
                choice.CmpReel = true;
        }
    }

    /// <summary>Yıl ve karşılaştırma yılının bütçe ve reel işaretleri.</summary>
    public sealed class ValueSelection
    {
        public bool SelBudget;
        public bool SelReel;
        public bool CmpBudget;
        public bool CmpReel;

        public bool Any => SelBudget || SelReel || CmpBudget || CmpReel;
        public bool AnyBudget => SelBudget || CmpBudget;
        public bool AnyReel => SelReel || CmpReel;
        public bool BothSides => AnyBudget && AnyReel;

        /// <summary>Servisin tek modu. İki taraf da işaretliyse kaynak dört kolonu da doldurur.</summary>
        public string LoadMode => BothSides ? "Bütçe Fiili" : AnyBudget ? "Bütçe" : "Fiili";

        /// <summary>Her yılda tam bir seri varsa fark, soldaki yıl eksi karşılaştırma yılıdır.</summary>
        public bool CrossYear
        {
            get
            {
                int left = (SelBudget ? 1 : 0) + (SelReel ? 1 : 0);
                int right = (CmpBudget ? 1 : 0) + (CmpReel ? 1 : 0);
                return left == 1 && right == 1;
            }
        }

        public static ValueSelection Reels()
        {
            return new ValueSelection { SelReel = true, CmpReel = true };
        }
    }
}
