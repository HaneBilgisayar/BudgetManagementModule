using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using ClosedXML.Excel;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;
using Sentez.Common.Report;


namespace BudgetManagementModule.PresentationModels
{
    public partial class WashKgChartPM : BudgetPMBase
    {
        string Amount(decimal value)
        {
            return value.ToString(_amountFormat, BudgetManagementConsts.Turkish);
        }

        List<string> Ticks(double min, double max)
        {
            var ticks = new List<string>(10);
            double span = max - min;
            for (int slice = 10; slice >= 1; slice--)
                ticks.Add(Compact((decimal)(min + span * slice / 10d)));
            return ticks;
        }

        string Compact(decimal value)
        {
            decimal abs = Math.Abs(value);
            string sign = value < 0m ? "-" : "";
            if (abs >= 1000000m)
                return sign + (abs / 1000000m).ToString("0.#", BudgetManagementConsts.Turkish) + " Mn";
            if (abs >= 1000m)
                return sign + (abs / 1000m).ToString("0.#", BudgetManagementConsts.Turkish) + " B";
            return Amount(value);
        }

        void ReadGroup(int companyId, int year, int compare)
        {
            DataTable grid;
            string error = YearCompareService.Load(companyId, year, compare, YearCompareService.BudgetGroup, "Bütçe Fiili", out grid);
            _groupGrid = string.IsNullOrEmpty(error) ? grid : null;
            if (!string.IsNullOrEmpty(error))
                StatusText = error;
            RebuildGroupChoices();
            SliceGroup();
        }

        void RebuildGroupChoices()
        {
            var choices = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (_groupGrid != null)
            {
                foreach (DataRow row in _groupGrid.Rows)
                {
                    string code = BudgetDb.Str(row["Code"]);
                    if (code.Length == 0 || !seen.Add(code))
                        continue;
                    string name = BudgetDb.Str(row["Name"]);
                    choices.Add(name.Length == 0 ? code : code + " — " + name);
                }
            }
            choices.Sort(StringComparer.CurrentCultureIgnoreCase);
            string keep = _selectedGroup;
            _groupGuard = true;
            GroupChoices = choices;
            _selectedGroup = "";
            foreach (string choice in choices)
            {
                if (string.Equals(choice, keep, StringComparison.Ordinal) || string.Equals(GroupKey(choice), GroupKey(keep), StringComparison.OrdinalIgnoreCase))
                {
                    _selectedGroup = choice;
                    break;
                }
            }
            if (_selectedGroup.Length == 0 && choices.Count > 0)
                _selectedGroup = choices[0];
            _groupGuard = false;
            OnPropertyChanged(nameof(GroupChoices));
            OnPropertyChanged(nameof(SelectedGroup));
            OnPropertyChanged(nameof(ChartSubtitle));
        }

        void SliceGroup()
        {
            _budget = new decimal[13];
            _actual = new decimal[13];
            _budgetPrior = new decimal[13];
            _actualPrior = new decimal[13];
            _wBudget = new decimal[13];
            _wActual = new decimal[13];
            _wBudgetPrior = new decimal[13];
            _wActualPrior = new decimal[13];
            if (_groupGrid == null)
                return;
            string code = GroupKey(_selectedGroup);
            if (code.Length == 0)
                return;
            foreach (DataRow row in _groupGrid.Rows)
            {
                if (!string.Equals(BudgetDb.Str(row["Code"]), code, StringComparison.OrdinalIgnoreCase))
                    continue;
                int month = BudgetDb.Int(row["Month"]);
                if (month < 1 || month > 12)
                    continue;
                _budget[month] += BudgetDb.Dec(row["BudgetThis"]);
                _actual[month] += BudgetDb.Dec(row["ActualThis"]);
                _budgetPrior[month] += BudgetDb.Dec(row["BudgetPrior"]);
                _actualPrior[month] += BudgetDb.Dec(row["ActualPrior"]);
            }
        }

        static string GroupKey(string choice)
        {
            if (string.IsNullOrWhiteSpace(choice))
                return "";
            int cut = choice.IndexOf(" — ", StringComparison.Ordinal);
            return (cut < 0 ? choice : choice.Substring(0, cut)).Trim();
        }

        decimal Aggregate(decimal[] values, decimal[] weight, int[] months)
        {
            if (_page != PageNet)
                return Sum(values, months);
            decimal numerator = 0m;
            decimal kg = 0m;
            if (values == null || months == null)
                return 0m;
            foreach (int month in months)
            {
                if (month < 1 || month >= values.Length)
                    continue;
                decimal w = weight != null && month < weight.Length ? weight[month] : 0m;
                if (w == 0m)
                    continue;
                numerator += values[month] * w;
                kg += w;
            }
            return kg == 0m ? 0m : numerator / kg;
        }

        static decimal Sum(decimal[] values, int[] months)
        {
            decimal total = 0m;
            if (values == null || months == null)
                return total;
            foreach (int month in months)
                if (month >= 1 && month < values.Length)
                    total += values[month];
            return total;
        }

        void ReadProfit(int companyId, int year, int compare)
        {
            ReadProfitYear(companyId, year, out _budget, out _actual, out _wBudget, out _wActual, out _eBudget, out _eActual);
            ReadProfitYear(companyId, compare, out _budgetPrior, out _actualPrior, out _wBudgetPrior, out _wActualPrior, out _eBudgetPrior, out _eActualPrior);
        }

        /// <summary>Karşılaştırma Sonuçları kapak satırı. Bütçe Months, fiili ActualMonths.</summary>
        static void ReadProfitYear(int companyId, int year, out decimal[] karBudget, out decimal[] karActual, out decimal[] ahBudget, out decimal[] ahActual, out decimal[] ebitdaBudget, out decimal[] ebitdaActual)
        {
            karBudget = new decimal[13];
            karActual = new decimal[13];
            ahBudget = new decimal[13];
            ahActual = new decimal[13];
            ebitdaBudget = new decimal[13];
            ebitdaActual = new decimal[13];
            foreach (BudgetReportResultRow row in BudgetDetailEngine.CoverCompareRows(companyId, year, true))
            {
                if (row?.LineCode == null)
                    continue;
                if (row.LineCode.Equals("KAR", StringComparison.OrdinalIgnoreCase))
                {
                    CopyMonths(row.Months, karBudget);
                    CopyMonths(row.ActualMonths, karActual);
                }
                else if (row.LineCode.Equals("KAR_AMORT", StringComparison.OrdinalIgnoreCase))
                {
                    CopyMonths(row.Months, ahBudget);
                    CopyMonths(row.ActualMonths, ahActual);
                }
                else if (row.LineCode.Equals("EBITDA", StringComparison.OrdinalIgnoreCase))
                {
                    CopyMonths(row.Months, ebitdaBudget);
                    CopyMonths(row.ActualMonths, ebitdaActual);
                }
            }
        }

        static void CopyMonths(decimal[] source, decimal[] target)
        {
            if (source == null || target == null)
                return;
            Array.Copy(source, target, Math.Min(source.Length, target.Length));
        }

        void ReadSeries(int companyId, int year, bool budget, out decimal[] values, out decimal[] weight)
        {
            values = new decimal[13];
            weight = new decimal[13];
            CoverData data = budget
                ? BudgetCoverService.ReadBudget(companyId, year)
                : BudgetCoverService.ReadActual(companyId, year);
            if (data == null)
                return;
            bool[] use = new bool[13];
            for (int month = 1; month <= 12; month++)
                use[month] = true;
            if (_page != PageNet)
            {
                if (data.Tonaj != null)
                    values = data.Tonaj;
                return;
            }
            CoverLine picked = null;
            CoverLine ton = null;
            foreach (CoverLine line in BudgetCoverService.BuildForm(data, use, false))
            {
                if (line == null)
                    continue;
                if (line.Code == "NET_KG")
                    picked = line;
                else if (line.Code == "TONAJ")
                    ton = line;
            }
            if (picked?.Months != null)
                values = picked.Months;
            if (ton?.Months != null)
                weight = ton.Months;
        }

        static int[] AllMonths()
        {
            return Enumerable.Range(1, 12).ToArray();
        }

        int[] ColumnMonths()
        {
            if (_period != "Dönemsel")
                return AllMonths();
            int[] months = _policy?.ReadMonths();
            return months == null || months.Length == 0 ? Array.Empty<int>() : months;
        }
    }
}
