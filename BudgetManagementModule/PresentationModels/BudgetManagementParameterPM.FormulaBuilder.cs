using BudgetManagementModule.Common;
using Sentez.Common.Commands;
using Sentez.Common.InformationMessages;
using Sentez.Common.PresentationModels;
using Sentez.Common.Utilities;
using Sentez.Localization;
using System;
using System.Collections.Generic;
using System.Data;
using System.Text;
using System.Windows.Controls;
using System.Windows.Input;
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;

namespace BudgetManagementModule.PresentationModels
{
    public partial class BudgetManagementParameterPM : PMDesktop
    {
        void EnsureRowRefs()
        {
            if (Lists == null)
                return;
            List<string> displays = new List<string> { "" };
            List<string> values = new List<string> { "" };
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string[] pair in FixedRowRefs)
                AddRowRef(displays, values, seen, pair[0], pair[1]);
            int companyId = ParameterCompanyId ?? BudgetDb.CompanyId;
            if (companyId > 0)
            {
                DataTable groups = BudgetDb.Query("ParameterRowRefs", @"
SELECT BudgetGroupCode, BudgetGroupName
FROM Erp_BudgetMainGroup WITH (NOLOCK)
WHERE CompanyId = @C AND ISNULL(IsDeleted, 0) = 0
ORDER BY BudgetGroupCode", BudgetDb.Args("C", companyId));
                foreach (DataRow group in groups.Rows)
                    AddRowRef(displays, values, seen, BudgetDb.Str(group["BudgetGroupCode"]), BudgetDb.Str(group["BudgetGroupName"]));
            }
            TakeRowRefs(_formulas, displays, values, seen);
            if (Lists.Contains(RowRefListName))
                Lists.ClearValues(RowRefListName);
            Lists.AddLookupList(RowRefListName, "Display", typeof(string), displays.ToArray(), "Value", typeof(string), values.ToArray());
            FillFormulaOperands();
        }

        void FillFormulaOperands()
        {
            List<FormulaOperand> next = new List<FormulaOperand>();
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string[] pair in FixedRowRefs)
                AddOperand(next, seen, pair[0], pair[1]);
            int companyId = ParameterCompanyId ?? BudgetDb.CompanyId;
            if (companyId > 0)
            {
                DataTable groups = BudgetDb.Query("FormulaOperands", @"
SELECT BudgetGroupCode, BudgetGroupName
FROM Erp_BudgetMainGroup WITH (NOLOCK)
WHERE CompanyId = @C AND ISNULL(IsDeleted, 0) = 0
ORDER BY BudgetGroupCode", BudgetDb.Args("C", companyId));
                foreach (DataRow group in groups.Rows)
                    AddOperand(next, seen, BudgetDb.Str(group["BudgetGroupCode"]), BudgetDb.Str(group["BudgetGroupName"]));
            }
            if (_formulas != null)
            {
                foreach (DataRow row in _formulas.Rows)
                {
                    if (row.RowState == DataRowState.Deleted)
                        continue;
                    AddOperand(next, seen, Cell(row, "Code"), Cell(row, "Name"));
                }
            }
            FormulaOperands.Clear();
            foreach (FormulaOperand operand in next)
                FormulaOperands.Add(operand);
        }

        static void AddOperand(List<FormulaOperand> list, HashSet<string> seen, string code, string name)
        {
            code = (code ?? "").Trim();
            string key = Fold(code);
            if (key.Length == 0 || !seen.Add(key))
                return;
            name = (name ?? "").Trim();
            list.Add(new FormulaOperand
            {
                Code = code,
                Display = name.Length == 0 || Fold(name) == key ? code : code + " — " + name
            });
        }

        void AppendSelectedOperand()
        {
            if (SelectedOperand == null)
            {
                SysMng.ActWndMng.ShowMsg(SLanguage.GetString("Detay satır seçin."), ConstantStr.Warning);
                return;
            }
            AppendFormulaPiece(SelectedOperand.Code);
        }

        void AppendOperator(object parameter)
        {
            string symbol = parameter as string;
            if (string.IsNullOrEmpty(symbol))
                return;
            if (symbol.Length == 1 && (char.IsDigit(symbol[0]) || symbol[0] == '.'))
            {
                AppendFormulaPiece(symbol);
                return;
            }
            if (symbol != "+" && symbol != "-" && symbol != "*" && symbol != "/" && symbol != "(" && symbol != ")")
                return;
            AppendFormulaPiece(symbol);
        }

        void UndoFormula()
        {
            DataRow row = CurrentFormulaRow(true);
            if (row == null || FormulaIsLocked(row))
                return;
            row["Formula"] = DropLastToken(Cell(row, "Formula"));
            ShowFormulaDraft(row);
        }

        void ClearFormula()
        {
            DataRow row = CurrentFormulaRow(true);
            if (row == null || FormulaIsLocked(row))
                return;
            row["Formula"] = "";
            ShowFormulaDraft(row);
        }

        void AppendFormulaPiece(string piece)
        {
            DataRow row = CurrentFormulaRow(true);
            if (row == null || FormulaIsLocked(row))
                return;
            row["Formula"] = Cell(row, "Formula") + piece;
            ShowFormulaDraft(row);
        }

        bool FormulaIsLocked(DataRow row)
        {
            if (!LockedOf(row))
                return false;
            SysMng.ActWndMng.ShowMsg(SLanguage.GetString("Formül kilitli. Tanım değiştirilemez."), ConstantStr.Warning);
            return true;
        }

        DataRow CurrentFormulaRow(bool warn)
        {
            LiveGridControl grid = FCtrl("FormulaGrid") as LiveGridControl;
            DataRowView item = grid == null ? null : grid.CurrentItem as DataRowView;
            if (item != null && item.Row != null && item.Row.RowState != DataRowState.Detached && item.Row.RowState != DataRowState.Deleted)
                return item.Row;
            if (warn)
                SysMng.ActWndMng.ShowMsg(SLanguage.GetString("Formül satırı seçin."), ConstantStr.Warning);
            return null;
        }

        void OnFormulaCurrentChanged(object sender, EventArgs e)
        {
            ShowFormulaDraft(CurrentFormulaRow(false));
        }

        void OnOperandDoubleClick(object sender, MouseButtonEventArgs e)
        {
            AppendSelectedOperand();
        }

        void ShowFormulaDraft(DataRow row)
        {
            FormulaDraft = row == null ? "" : Cell(row, "Formula");
            PaintOperands(FormulaDraft);
            _syncLock = true;
            try
            {
                FormulaLocked = LockedOf(row);
            }
            finally
            {
                _syncLock = false;
            }
        }

        void PaintOperands(string formula)
        {
            HashSet<string> tokens = FormulaTokens(formula);
            foreach (FormulaOperand operand in FormulaOperands)
                operand.Used = operand != null && tokens.Contains(Fold(operand.Code));
        }

        static HashSet<string> FormulaTokens(string formula)
        {
            HashSet<string> tokens = new HashSet<string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(formula))
                return tokens;
            StringBuilder word = new StringBuilder();
            foreach (char character in formula)
            {
                if (char.IsLetterOrDigit(character))
                {
                    word.Append(character);
                    continue;
                }
                if (word.Length > 0)
                {
                    tokens.Add(Fold(word.ToString()));
                    word.Clear();
                }
            }
            if (word.Length > 0)
                tokens.Add(Fold(word.ToString()));
            return tokens;
        }

        static bool LockedOf(DataRow row)
        {
            if (row == null || row.Table == null || !row.Table.Columns.Contains("Locked") || row.IsNull("Locked"))
                return false;
            object value = row["Locked"];
            if (value is bool bit)
                return bit;
            string text = Convert.ToString(value).Trim();
            return text == "1" || text.Equals("True", StringComparison.OrdinalIgnoreCase);
        }

        static string DropLastToken(string formula)
        {
            string text = (formula ?? "").TrimEnd();
            if (text.Length == 0)
                return "";
            int index = text.Length - 1;
            if (!char.IsLetterOrDigit(text[index]))
                return text.Substring(0, index).TrimEnd();
            while (index >= 0 && char.IsLetterOrDigit(text[index]))
                index--;
            return text.Substring(0, index + 1).TrimEnd();
        }

        static void TakeRowRefs(DataTable table, List<string> displays, List<string> values, HashSet<string> seen)
        {
            if (table == null)
                return;
            bool parent = table.Columns.Contains("ParentCode");
            foreach (DataRow row in table.Rows)
            {
                if (row.RowState == DataRowState.Deleted)
                    continue;
                AddRowRef(displays, values, seen, Cell(row, "Code"), Cell(row, "Name"));
                AddRowRef(displays, values, seen, Cell(row, "LineCode"), "");
                if (parent)
                    AddRowRef(displays, values, seen, Cell(row, "ParentCode"), "");
            }
        }

        static void AddRowRef(List<string> displays, List<string> values, HashSet<string> seen, string code, string name)
        {
            code = (code ?? "").Trim();
            string key = Fold(code);
            if (key.Length == 0 || !seen.Add(key))
                return;
            name = (name ?? "").Trim();
            displays.Add(name.Length == 0 || Fold(name) == key ? code : code + " — " + name);
            values.Add(code);
        }

        void OnFormulaChanged(object sender, DataColumnChangeEventArgs e)
        {
            if (e.Column == null)
                return;
            if (e.Column.ColumnName != "Locked" && e.Column.ColumnName != "Formula")
                return;
            if (e.Row == CurrentFormulaRow(false))
                ShowFormulaDraft(e.Row);
        }

        void WireFormulaBuilder()
        {
            LiveGridControl grid = FCtrl("FormulaGrid") as LiveGridControl;
            if (grid != null)
            {
                grid.CurrentItemChanged -= OnFormulaCurrentChanged;
                grid.CurrentItemChanged += OnFormulaCurrentChanged;
            }
            ListBox list = FCtrl("FormulaOperandList") as ListBox;
            if (list != null)
            {
                list.MouseDoubleClick -= OnOperandDoubleClick;
                list.MouseDoubleClick += OnOperandDoubleClick;
            }
        }
    }
}
