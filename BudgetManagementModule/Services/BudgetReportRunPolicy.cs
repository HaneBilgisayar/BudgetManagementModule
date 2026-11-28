using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using BudgetManagementModule.Common;
using Prism.Ioc;
using Sentez.Common;
using Sentez.Common.Report;
using Sentez.Data.MetaData;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Bütçe rapor çalıştırma seçenekleri. CheckedComboBox kalıbı:
    /// InventoryRprModule/RawMaterialRequirementRpr, GLRprModule/BankGLIntegrationCollationRpr.
    /// </summary>
    public class BudgetReportRunPolicy : BudgetOptionPolicy
    {
        public const string YearOption = "OptionsGroupYear";
        public const string PeriodOption = "OptionsGroupPeriod";
        public const string MonthGroup = "OptionsGroupMonths";
        public const string HideUnbudgetedOption = "OptionsGroupHideUnbudgeted";
        public const string ValueModeOption = "OptionsGroupValueMode";
        public const string VarianceOption = "OptionsGroupVariance";
        public const string RateOption = "OptionsGroupRate";
        public const string ColumnGroup = "OptionsGroupColumns";
        public const string ShowAccountOption = "ShowAccount";
        public const string ShowCostCenterOption = "ShowCostCenter";
        public const string GroupByOption = "GroupByReportCard";
        public const string ClosePeriodOption = "OptionsGroupClosePeriod";

        readonly string _reportCode;
        readonly int _defaultValueMode;
        readonly bool _isGenel;

        RepOps _varianceOps;
        RepOps _rateOps;

        public BudgetReportRunPolicy(IContainerExtension container, string reportCode, int defaultValueMode, bool isGenel)
            : base(container)
        {
            _reportCode = reportCode ?? string.Empty;
            _defaultValueMode = defaultValueMode < 1 || defaultValueMode > 3 ? 2 : defaultValueMode;
            _isGenel = isGenel;
            Name = "BudgetReportRunPolicy_" + _reportCode;
        }

        public override void LoadOptions()
        {
            base.LoadOptions();
            Drop(QuietRowOption);

            AddYearList(YearOption, SLanguage.GetString("Yıl"), DateTime.Today.Year - 5, BudgetSettings.WorkingYear);

            RepOps period = AddOptionGroup(PeriodOption, SLanguage.GetString("Dönem"), false, EditorType.ComboBox);
            period.AddItem("Yıllık", SLanguage.GetString("Yıllık"));
            period.AddItem("Aylık", SLanguage.GetString("Aylık"));
            period.AddItem("Dönemsel", SLanguage.GetString("Dönemsel"));
            period.SelItem("Aylık");

            AddMonthChecks(MonthGroup);
            MonthsOps.Visibility = Visibility.Visible;

            RepOps hide = AddOptionGroup(HideUnbudgetedOption, SLanguage.GetString("Bakiye"), false, EditorType.ComboBox);
            hide.AddItem(0, SLanguage.GetString("Hepsi"));
            hide.AddItem(1, SLanguage.GetString("Bakiyeli"));
            hide.SelItem(0);

            RepOps mode = AddOptionGroup(ValueModeOption, SLanguage.GetString("Veri Değerleri"), false, EditorType.ComboBox);
            mode.AddItem(3, SLanguage.GetString("Fiili Değerler"));
            mode.AddItem(2, SLanguage.GetString("Bütçe Değerler"));
            mode.AddItem(1, SLanguage.GetString("Fiili - Bütçe"));
            mode.SelItem(_defaultValueMode);

            _varianceOps = AddOptionGroup(VarianceOption, SLanguage.GetString("Fark"), false, EditorType.ComboBox);
            _varianceOps.AddItem(1, SLanguage.GetString("Evet"));
            _varianceOps.AddItem(0, SLanguage.GetString("Hayır"));
            _varianceOps.SelItem(1);

            _rateOps = AddOptionGroup(RateOption, SLanguage.GetString("Oran"), false, EditorType.ComboBox);
            _rateOps.AddItem(1, SLanguage.GetString("Evet"));
            _rateOps.AddItem(0, SLanguage.GetString("Hayır"));
            _rateOps.SelItem(1);

            if (_isGenel)
            {
                RepOps cols = AddOptionGroup(ColumnGroup, SLanguage.GetString("Kolon"), true, EditorType.CheckBox);
                cols.AddOption(ShowAccountOption, SLanguage.GetString("Hesap"), Visibility.Visible).IsChecked = true;
                cols.AddOption(ShowCostCenterOption, SLanguage.GetString("Masraf yeri"), Visibility.Visible).IsChecked = true;
                cols.AddOption(GroupByOption, SLanguage.GetString("Grupla"), Visibility.Visible).IsChecked = false;
            }

            // OpsComboBox/CheckedCombo şablonunda Visibility yalnızca editöre bağlı;
            // caption sızmasın diye satırı OptionsList'ten çıkar/ekle.
            SyncDependentVisibility();
        }

        /// <summary>Listede olsun olmasın tüm seçenek düğümlerini dolaşır (PropertyChanged hook için).</summary>
        public override void VisitAllOptions(Action<RepOps> visit)
        {
            if (visit == null)
                return;
            if (OptionsList != null)
            {
                foreach (RepOps ops in OptionsList.ToList())
                    VisitNode(ops, visit);
            }
            VisitNode(MonthsOps, visit);
            VisitNode(_varianceOps, visit);
            VisitNode(_rateOps, visit);
        }

        /// <summary>Kapanış kaydı. Aynı ayın birden fazla sürümü ayrı satırdır.</summary>
        public void FillClosePeriods(IReadOnlyList<KeyValuePair<long, string>> periods, long selectedId)
        {
            RepOps ops = FindOption(ClosePeriodOption);
            if (ops == null)
                ops = AddOptionGroup(ClosePeriodOption, SLanguage.GetString("Kapatma dönemi"), false, EditorType.ComboBox);
            else
                ops.Caption = SLanguage.GetString("Kapatma dönemi");
            if (ops.Items is IList items)
                items.Clear();
            if (periods == null || periods.Count == 0)
            {
                ops.AddItem("0", SLanguage.GetString("Kapanış yok"));
                ops.SelItem("0");
                return;
            }
            string pick = periods[0].Key.ToString(CultureInfo.InvariantCulture);
            foreach (KeyValuePair<long, string> period in periods)
            {
                string id = period.Key.ToString(CultureInfo.InvariantCulture);
                ops.AddItem(id, string.IsNullOrEmpty(period.Value) ? id : period.Value);
                if (period.Key == selectedId)
                    pick = id;
            }
            ops.SelItem(pick);
        }

        public void KeepBudgetValues()
        {
            FindOption(ValueModeOption)?.SelItem(2);
            Drop(ValueModeOption);
            Drop(VarianceOption);
            Drop(RateOption);
        }

        /// <summary>İki değer yan yana kalır. Veri seçimi listeden çıkar. Fark ve oran durur.</summary>
        public void LockPairedValues()
        {
            FindOption(ValueModeOption)?.SelItem(1);
            Drop(ValueModeOption);
            SyncDependentVisibility();
        }

        /// <summary>Veri seçimini fiilide tutar. Bütçe, fark ve oran listeden çıkar.</summary>
        public void KeepActualValues()
        {
            FindOption(ValueModeOption)?.SelItem(3);
            Drop(ValueModeOption);
            Drop(VarianceOption);
            Drop(RateOption);
        }

        void Drop(string name)
        {
            if (OptionsList == null || string.IsNullOrEmpty(name))
                return;
            for (int i = OptionsList.Count - 1; i >= 0; i--)
            {
                if (string.Equals(OptionsList[i].Name, name, StringComparison.OrdinalIgnoreCase))
                    OptionsList.RemoveAt(i);
            }
        }

        public void SyncDependentVisibility()
        {
            // Aylar CheckListCombo her zaman görünür (Dönem Aylık/Yıllık olsa da).
            // Seçim yalnızca Dönem=Dönemsel iken grid kolonlarını etkiler (BudgetReportOptionGrid.ShownMonths).
            if (MonthsOps != null)
            {
                MonthsOps.Visibility = Visibility.Visible;
                SetListed(MonthsOps, true, PeriodOption);
            }

            int mode = ReadInt(ValueModeOption, _defaultValueMode);
            bool paired = mode == 1;
            SetListed(_varianceOps, paired, ValueModeOption);
            SetListed(_rateOps, paired, paired ? VarianceOption : ValueModeOption);
        }

        void SetListed(RepOps ops, bool include, string insertAfterName)
        {
            if (ops == null || OptionsList == null)
                return;

            ObservableCollection<RepOps> list = OptionsList;
            bool inList = list.Contains(ops);
            if (include)
            {
                ops.Visibility = Visibility.Visible;
                if (inList)
                    return;
                int after = IndexOf(insertAfterName);
                if (after >= 0 && after + 1 <= list.Count)
                    list.Insert(after + 1, ops);
                else
                    list.Add(ops);
            }
            else if (inList)
            {
                list.Remove(ops);
            }
        }

        int IndexOf(string name)
        {
            if (OptionsList == null || string.IsNullOrEmpty(name))
                return -1;
            for (int i = 0; i < OptionsList.Count; i++)
            {
                if (string.Equals(OptionsList[i].Name, name, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return -1;
        }

        protected override object SelectedValue(string optionName)
        {
            object selected = SelectedOpsItem(optionName);
            if (selected == null && string.Equals(optionName, VarianceOption, StringComparison.OrdinalIgnoreCase))
                selected = _varianceOps?.selectedItem;
            if (selected == null && string.Equals(optionName, RateOption, StringComparison.OrdinalIgnoreCase))
                selected = _rateOps?.selectedItem;
            if (selected is ObjPair pair)
                return pair.Value;
            return selected;
        }

        public bool[] ReadMonths()
        {
            return ReadMonthFlags();
        }
    }
}
