using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;

namespace BudgetManagementModule.Services.Workbook
{
    /// <summary>
    /// Gider ve gelir sekmelerinde bütçe/fiili kolonlarını ve satırlarını yazar.
    /// Sütun: gider her ay Bütçe, Fiili, Fark, Sapma; gelir her ay Bütçe ve Fiili. Sağda Bütçe, Fiili, Fark, Sapma toplamı.
    /// Satır: ay kolonlarında tutar; fiili ayrı alt satırdadır ve fiili 0 ise eklenmez.
    /// </summary>
    internal sealed class VarianceWriter
    {
        readonly WorkbookTable _table;
        readonly WorkbookState _state;
        readonly bool _monthDiff;
        readonly List<int> _months;
        readonly string _reelLabelField;

        public VarianceWriter(WorkbookTable table, WorkbookState state, bool monthDiff, string reelLabelField)
        {
            _table = table;
            _state = state;
            _monthDiff = monthDiff;
            _months = state.ColumnMonths.ToList();
            _reelLabelField = reelLabelField;
        }

        static string B(int m) => "B" + WorkbookMath.Mm(m);
        static string A(int m) => "A" + WorkbookMath.Mm(m);
        static string D(int m) => "D" + WorkbookMath.Mm(m);
        static string S(int m) => "S" + WorkbookMath.Mm(m);

        public void Columns()
        {
            string money = WorkbookFormats.Money2;
            bool beside = _state.Beside;
            foreach (int m in _months)
            {
                string month = WorkbookMath.MonthName(m);
                if (!beside)
                {
                    _table.Number(B(m), month, money);
                    continue;
                }
                _table.Number(B(m), month + " " + WorkbookMath.T("Bütçe"), money);
                _table.Number(A(m), month + " " + WorkbookMath.T("Fiili"), money).IsActual = true;
                if (_monthDiff)
                {
                    _table.Number(D(m), month + " " + WorkbookMath.T("Fark"), money);
                    WorkbookColumn rate = _table.Number(S(m), month + " " + WorkbookMath.T("Sapma"), WorkbookFormats.P1, 75);
                    rate.NullText = WorkbookFormats.Dash;
                }
            }

            if (!beside)
            {
                _table.Number("BT", WorkbookMath.T(_months.Count > 0 ? "Toplam" : "Tutar"), money, 125).Bold = true;
                if (!_monthDiff)
                {
                    _table.Number("DT", WorkbookMath.T("Fark"), money, 120);
                    _table.Number("ST", WorkbookMath.T("Sapma"), WorkbookFormats.P1, 80).NullText = WorkbookFormats.Dash;
                }
                return;
            }
            _table.Number("BT", WorkbookMath.T("Bütçe"), money, 125).Bold = true;
            WorkbookColumn actual = _table.Number("AT", WorkbookMath.T("Fiili"), money, 125);
            actual.Bold = true;
            actual.IsActual = true;
            _table.Number("DT", WorkbookMath.T("Fark"), money, 120).Bold = true;
            _table.Number("ST", WorkbookMath.T("Sapma"), WorkbookFormats.P1, 80).NullText = WorkbookFormats.Dash;
        }

        public void Write(string kind, Action<DataRow> labels, decimal[] budget, decimal[] actual, int accountId = 0, string key = null, bool tone = true)
        {
            decimal budgetTotal = Sum(budget);
            decimal actualTotal = Sum(actual);
            string rowTone = tone ? WorkbookTones.Of(budgetTotal, actualTotal) : null;
            string money = WorkbookFormats.Money2;
            DataRow row = _table.Add(kind, money, rowTone, key, accountId);
            labels(row);

            if (_state.Beside)
            {
                foreach (int m in _months)
                {
                    row[B(m)] = budget[m];
                    row[A(m)] = actual[m];
                    if (_monthDiff)
                    {
                        row[D(m)] = actual[m] - budget[m];
                        row[S(m)] = WorkbookMath.Deviation(budget[m], actual[m]);
                    }
                }
                row["BT"] = budgetTotal;
                row["AT"] = actualTotal;
                row["DT"] = actualTotal - budgetTotal;
                row["ST"] = WorkbookMath.Deviation(budgetTotal, actualTotal);
                return;
            }

            foreach (int m in _months)
                row[B(m)] = budget[m];
            row["BT"] = budgetTotal;
            if (!_monthDiff)
            {
                row["DT"] = actualTotal - budgetTotal;
                row["ST"] = WorkbookMath.Deviation(budgetTotal, actualTotal);
            }
            if (actualTotal == 0m && actual.All(v => v == 0m))
                return;

            DataRow reel = _table.Add(WorkbookKinds.Reel, money, null, (key ?? string.Empty) + ":R", accountId);
            reel[_reelLabelField] = WorkbookMath.T("Fiili");
            foreach (int m in _months)
                reel[B(m)] = actual[m];
            reel["BT"] = actualTotal;
        }

        static decimal Sum(decimal[] months)
        {
            decimal total = 0m;
            for (int m = 1; m <= 12; m++)
                total += months[m];
            return total;
        }
    }
}
