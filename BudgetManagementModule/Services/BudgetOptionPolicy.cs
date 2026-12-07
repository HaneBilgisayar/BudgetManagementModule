using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;
using Prism.Ioc;
using Sentez.Common;
using Sentez.Common.Report;
using Sentez.Data.MetaData;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Liste seçeneklerinin ortak okuması. Yıl tabanı ve ekrana özel kutular çağıranda kalır.
    /// </summary>
    public abstract class BudgetOptionPolicy : ReportBase
    {
        protected RepOps MonthsOps;
        string _monthOption = "OptionsGroupMonths";

        protected BudgetOptionPolicy(IContainerExtension container)
            : base(container)
        {
            Title = SLanguage.GetString("Seçenekler");
            WorkMode = ReportWorkMode.WorkList;
            OptionsPanelExpanded = true;
        }

        public const string QuietRowOption = "OptionsGroupQuietRow";
        public const int QuietHide = 1;
        public const int QuietShow = 0;

        public override void Init()
        {
            InitBegin();
            InitEnd();
        }

        public override void LoadOptions()
        {
            base.LoadOptions();
            AddQuietRowChoice();
        }

        /// <summary>Bütçe ve fiili birlikte boş olan satır. Varsayılan gizler.</summary>
        protected void AddQuietRowChoice()
        {
            if (FindOption(QuietRowOption) != null)
                return;
            RepOps quiet = AddOptionGroup(QuietRowOption, SLanguage.GetString("Sıfır satır"), false, EditorType.ComboBox);
            quiet.AddItem(QuietHide, SLanguage.GetString("Gizle"));
            quiet.AddItem(QuietShow, SLanguage.GetString("Göster"));
            quiet.SelItem(QuietHide);
        }

        public bool HideQuietRows => ReadInt(QuietRowOption, QuietHide) == QuietHide;

        protected RepOps AddYearList(string optionName, string caption, int oldest, int selected)
        {
            RepOps years = AddOptionGroup(optionName, caption, false, EditorType.ComboBox);
            for (int year = BudgetSettings.YearHigh(1); year >= BudgetSettings.YearLow(oldest); year--)
                years.AddItem(year, year.ToString(CultureInfo.InvariantCulture));
            years.SelItem(selected);
            return years;
        }

        protected RepOps AddMonthChecks(string optionName)
        {
            _monthOption = optionName;
            MonthsOps = AddOptionGroup(optionName, SLanguage.GetString("Aylar"), false, EditorType.CheckedComboBox);
            for (int month = 1; month <= 12; month++)
                MonthsOps.AddItem(month.ToString(CultureInfo.InvariantCulture), BudgetManagementConsts.MonthName(month));
            SelectAllMonths();
            return MonthsOps;
        }

        public virtual void VisitAllOptions(Action<RepOps> visit)
        {
            if (visit == null || OptionsList == null)
                return;
            foreach (RepOps ops in OptionsList.ToList())
                VisitNode(ops, visit);
            VisitNode(MonthsOps, visit);
        }

        protected static void VisitNode(RepOps ops, Action<RepOps> visit)
        {
            if (ops == null)
                return;
            visit(ops);
            if (ops.Children == null)
                return;
            foreach (RepOps child in ops.Children)
                VisitNode(child, visit);
        }

        public void SelectAllMonths()
        {
            if (MonthsOps?.Items == null || MonthsOps.Items.Count == 0)
                return;
            MonthsOps.selindex = -1;
            MonthsOps.selectedItem = MonthsOps.Items.Cast<object>().ToList();
        }

        public string ReadString(string optionName, string defaultValue)
        {
            object selected = SelectedValue(optionName);
            if (selected == null)
                return defaultValue;
            string text = selected.ToString();
            return string.IsNullOrWhiteSpace(text) ? defaultValue : text.Trim();
        }

        public int ReadInt(string optionName, int defaultValue)
        {
            object selected = SelectedValue(optionName);
            if (selected == null)
                return defaultValue;
            return int.TryParse(selected.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : defaultValue;
        }

        public virtual bool ReadChecked(string optionName, bool defaultValue)
        {
            RepOps ops = FindOption(optionName);
            return ops == null ? defaultValue : ops.IsChecked == true;
        }

        public string ChoiceStamp(RepOps ops)
        {
            if (ops == null)
                return string.Empty;
            return (ops.IsChecked == true ? "1" : "0") + "|" + StampValue(ops.selectedItem);
        }

        static string StampValue(object selected)
        {
            if (selected == null)
                return string.Empty;
            if (selected is string text)
                return text;
            if (selected is IList list)
            {
                List<string> keys = new List<string>();
                foreach (object item in list)
                    keys.Add(ItemKey(item));
                keys.Sort(StringComparer.Ordinal);
                return string.Join(",", keys);
            }
            return ItemKey(selected);
        }

        static string ItemKey(object item)
        {
            if (item == null)
                return string.Empty;
            if (item is ObjPair pair)
                return Convert.ToString(pair.Value, CultureInfo.InvariantCulture) ?? string.Empty;
            return Convert.ToString(item, CultureInfo.InvariantCulture) ?? string.Empty;
        }

        protected virtual object SelectedValue(string optionName)
        {
            object selected = SelectedOpsItem(optionName);
            if (selected is ObjPair pair)
                return pair.Value;
            return selected;
        }

        /// <summary>Seçilen aylar. emptyMeansAll iken boş seçim 1..12 döner. Değilse yalnız null seçim 1..12 döner.</summary>
        protected int[] ReadMonthNumbers(bool emptyMeansAll)
        {
            object raw = MonthsOps != null ? MonthsOps.selectedItem : SelectedOpsItem(_monthOption);
            IList list = raw as IList;
            if (list == null)
                return AllMonths();
            List<int> months = new List<int>();
            foreach (object item in list)
            {
                object value = item is ObjPair pair ? pair.Value : item;
                if (value != null && int.TryParse(value.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int month) && month >= 1 && month <= 12 && !months.Contains(month))
                    months.Add(month);
            }
            if (months.Count == 0 && emptyMeansAll)
                return AllMonths();
            months.Sort();
            return months.ToArray();
        }

        protected bool[] ReadMonthFlags()
        {
            bool[] selected = new bool[13];
            object raw = MonthsOps != null ? MonthsOps.selectedItem : SelectedOpsItem(_monthOption);
            IList list = raw as IList;
            if (list == null || list.Count == 0)
            {
                for (int month = 1; month <= 12; month++)
                    selected[month] = true;
                return selected;
            }
            foreach (object item in list)
            {
                object value = item is ObjPair pair ? pair.Value : item;
                if (value != null && int.TryParse(value.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int month) && month >= 1 && month <= 12)
                    selected[month] = true;
            }
            return selected;
        }

        static int[] AllMonths()
        {
            int[] months = new int[12];
            for (int month = 1; month <= 12; month++)
                months[month - 1] = month;
            return months;
        }
    }
}
