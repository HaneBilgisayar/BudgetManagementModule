using Sentez.Common.PresentationModels;
using Sentez.Common.Utilities;
using Sentez.Localization;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DevExpress.Xpf.Editors;
using DevExpress.Xpf.Editors.Settings;
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;

namespace BudgetManagementModule.PresentationModels
{
    public partial class BudgetManagementParameterPM : PMDesktop
    {
        void EnsureYearRuleList()
        {
            if (Lists == null || Lists.Contains(YearRuleListName))
                return;
            Lists.AddLookupList(YearRuleListName, "Display", typeof(string),
                new object[] { "Toplam", "Yeniden Hesap", "Sıfır Hariç Ortalama" },
                "Value", typeof(string),
                new object[] { "Sum", "Recompute", "AverageNonZero" });
        }

        void EnsurePersonnelEntryModeList()
        {
            if (Lists == null || Lists.Contains(PersonnelEntryModeListName))
                return;
            Lists.AddLookupList(PersonnelEntryModeListName, "Display", typeof(string),
                new object[] { SLanguage.GetString("Proje Bazında"), SLanguage.GetString("Departman Bazında") },
                "Value", typeof(int),
                new object[] { 1, 2 });
        }

        int _yearRuleTries;

        void LockYearRules()
        {
            _yearRuleTries++;
            bool formula = LockYearRule("FormulaGrid");
            WireFormulaBuilder();
            if (!formula && _yearRuleTries < 6)
                Application.Current?.Dispatcher.BeginInvoke(new Action(LockYearRules), DispatcherPriority.Background);
        }

        bool LockYearRule(string name)
        {
            LiveGridControl grid = FCtrl(name) as LiveGridControl;
            if (grid == null)
                return false;
            if (ApplyYearRuleLock(grid))
                return true;
            grid.Loaded -= OnYearRuleGridLoaded;
            grid.Loaded += OnYearRuleGridLoaded;
            return false;
        }

        void OnYearRuleGridLoaded(object sender, RoutedEventArgs e)
        {
            ApplyYearRuleLock(sender as LiveGridControl);
        }

        bool ApplyYearRuleLock(LiveGridControl grid)
        {
            if (grid == null || grid.Columns == null)
                return false;
            bool found = false;
            foreach (GridColumn column in grid.Columns)
            {
                if (column == null)
                    continue;
                ComboBoxEditSettings combo = column.EditSettings as ComboBoxEditSettings;
                if (combo != null)
                    combo.IsTextEditable = false;
                if (column.FieldName != "YearRule")
                    continue;
                found = true;
                ComboBoxEditSettings settings = combo;
                if (settings == null && column.EditSettings != null)
                {
                    var editable = column.EditSettings.GetType().GetProperty("IsTextEditable");
                    if (editable != null && editable.CanWrite)
                        editable.SetValue(column.EditSettings, false);
                    continue;
                }
                if (settings == null)
                {
                    settings = new ComboBoxEditSettings();
                    column.EditSettings = settings;
                    if (Lists != null && Lists.Contains(YearRuleListName))
                        settings.ItemsSource = Lists[YearRuleListName];
                    settings.DisplayMember = "Display";
                    settings.ValueMember = "Value";
                }
                settings.IsTextEditable = false;
            }
            return found;
        }

        static string YearRuleOf(string value)
        {
            if (value.Length == 0 || value.Equals("Sum", StringComparison.OrdinalIgnoreCase))
                return "Sum";
            if (value.Equals("Recompute", StringComparison.OrdinalIgnoreCase))
                return "Recompute";
            if (value.Equals("AverageNonZero", StringComparison.OrdinalIgnoreCase))
                return "AverageNonZero";
            return null;
        }

    }
}
