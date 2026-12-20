using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using ClosedXML.Excel;
using DevExpress.Data;
using DevExpress.Data.Filtering;
using DevExpress.Data.Filtering.Helpers;
using DevExpress.Xpf.Core.ConditionalFormatting;
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>
    /// Gelir ve gider hesap kartları: bütçe grup kodu ve etiket kodu satırda açılır listeden değişir.
    /// Kolon süzgeci kimlik yerine kod ve ad kolonlarını listeler. İki ekran da bu sınıfı kullanır.
    /// </summary>

    public abstract partial class BudgetAccountListPM : BudgetPMBase
    {
        internal List<AccountFilterChoice> LookupChoices(string field)
        {
            string codeColumn = field == "TagId" ? "TagCode" : "BudgetGroupCode";
            string nameColumn = field == "TagId" ? "TagName" : "BudgetGroupName";
            Dictionary<int, AccountFilterChoice> map = new Dictionary<int, AccountFilterChoice>();
            foreach (DataRow row in LiveRows(_accounts))
            {
                int id = ToInt(row[field]);
                if (map.ContainsKey(id))
                    continue;
                string code = BudgetDb.Str(row[codeColumn]);
                string name = BudgetDb.Str(row[nameColumn]);
                if (string.IsNullOrWhiteSpace(code))
                    code = Text("(Boş)");
                map[id] = new AccountFilterChoice(id, code, name);
            }
            return map.Values
                .OrderBy(choice => choice.Code, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(choice => choice.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        internal HashSet<int> SelectedLookupIds(string field)
        {
            LiveGridControl grid = FCtrl<LiveGridControl>(GridName);
            CriteriaOperator criteria = grid?.GetColumnFilterCriteria(field);
            if (ReferenceEquals(criteria, null))
                return null;
            HashSet<int> ids = new HashSet<int>();
            return CollectIds(criteria, ids) ? ids : null;
        }

        internal void ApplyLookupFilter(string field, IReadOnlyList<int> ids, int total)
        {
            LiveGridControl grid = FCtrl<LiveGridControl>(GridName);
            if (grid == null)
                return;
            if (ids == null || ids.Count >= total)
            {
                grid.ClearColumnFilter(field);
                return;
            }
            if (ids.Count == 0)
            {
                grid.MergeColumnFilters(new BinaryOperator(field, -1, BinaryOperatorType.Equal));
                return;
            }
            CriteriaOperator[] values = ids.Select(id => (CriteriaOperator)new OperandValue(id)).ToArray();
            grid.MergeColumnFilters(new InOperator(new OperandProperty(field), values));
        }

        void OnFilterDisplayText(object sender, CustomFilterDisplayTextEventArgs e)
        {
            if (!TryFilterId(e.Value, out int id))
                return;
            if (id < 0)
            {
                e.Value = Text("Seçim yok");
                return;
            }
            if (id == 0)
                return;
            string label = FilteredLabel(id);
            if (!string.IsNullOrEmpty(label))
                e.Value = label;
        }

        string FilteredLabel(int id)
        {
            LiveGridControl grid = FCtrl<LiveGridControl>(GridName);
            if (grid == null)
                return null;
            if (CriteriaHasId(grid.GetColumnFilterCriteria("BudgetGroupId"), id))
                return LookupChoices("BudgetGroupId").FirstOrDefault(choice => choice.Id == id)?.Label;
            if (CriteriaHasId(grid.GetColumnFilterCriteria("TagId"), id))
                return LookupChoices("TagId").FirstOrDefault(choice => choice.Id == id)?.Label;
            return null;
        }

        static bool CriteriaHasId(CriteriaOperator criteria, int id)
        {
            HashSet<int> ids = new HashSet<int>();
            return CollectIds(criteria, ids) && ids.Contains(id);
        }

        static bool CollectIds(CriteriaOperator criteria, HashSet<int> ids)
        {
            if (ReferenceEquals(criteria, null))
                return false;
            if (criteria is InOperator set)
            {
                if (set.Operands == null || set.Operands.Count == 0)
                    return false;
                foreach (CriteriaOperator item in set.Operands)
                {
                    if (!(item is OperandValue value) || !TryFilterId(value.Value, out int id))
                        return false;
                    ids.Add(id);
                }
                return true;
            }
            if (criteria is BinaryOperator binary && binary.OperatorType == BinaryOperatorType.Equal)
            {
                OperandValue value = binary.RightOperand as OperandValue ?? binary.LeftOperand as OperandValue;
                if (ReferenceEquals(value, null) || !TryFilterId(value.Value, out int id))
                    return false;
                ids.Add(id);
                return true;
            }
            if (criteria is GroupOperator group && group.OperatorType == GroupOperatorType.Or)
            {
                if (group.Operands == null || group.Operands.Count == 0)
                    return false;
                foreach (CriteriaOperator item in group.Operands)
                {
                    if (!CollectIds(item, ids))
                        return false;
                }
                return true;
            }
            return false;
        }

        static bool TryFilterId(object value, out int id)
        {
            switch (value)
            {
                case int number:
                    id = number;
                    return true;
                case short number:
                    id = number;
                    return true;
                case byte number:
                    id = number;
                    return true;
                case long number when number <= int.MaxValue && number >= int.MinValue:
                    id = (int)number;
                    return true;
                default:
                    id = 0;
                    return false;
            }
        }

        static void OnSubstituteFilter(object sender, SubstituteFilterEventArgs e)
        {
            if (ReferenceEquals(e.Filter, null))
                return;
            e.Filter = new CodeFilterRewriter().Rewrite(e.Filter);
        }

        sealed class CodeFilterRewriter : ClientCriteriaVisitorBase
        {
            public CriteriaOperator Rewrite(CriteriaOperator filter)
            {
                return Process(filter);
            }

            protected override CriteriaOperator Visit(BinaryOperator theOperator)
            {
                if (theOperator.RightOperand is OperandValue value && value.Value is string && CodeField(theOperator.LeftOperand, out string field))
                    return new BinaryOperator(field, (string)value.Value, theOperator.OperatorType);
                return base.Visit(theOperator);
            }

            protected override CriteriaOperator Visit(FunctionOperator theOperator)
            {
                if (theOperator.Operands.Count > 1 && CodeField(theOperator.Operands[0], out string field) && HasText(theOperator))
                {
                    CriteriaOperator[] operands = new CriteriaOperator[theOperator.Operands.Count];
                    operands[0] = new OperandProperty(field);
                    for (int i = 1; i < operands.Length; i++)
                        operands[i] = theOperator.Operands[i];
                    return new FunctionOperator(theOperator.OperatorType, operands);
                }
                return base.Visit(theOperator);
            }

            protected override CriteriaOperator Visit(InOperator theOperator)
            {
                if (CodeField(theOperator.LeftOperand, out string field) && theOperator.Operands != null && theOperator.Operands.Count > 0 && theOperator.Operands.All(item => item is OperandValue value && value.Value is string))
                    return new InOperator(field, theOperator.Operands.Cast<OperandValue>().Select(item => item.Value).ToArray());
                return base.Visit(theOperator);
            }

            static bool HasText(FunctionOperator theOperator)
            {
                for (int i = 1; i < theOperator.Operands.Count; i++)
                {
                    if (theOperator.Operands[i] is OperandValue value && value.Value is string)
                        return true;
                }
                return false;
            }

            static bool CodeField(CriteriaOperator operand, out string field)
            {
                field = null;
                if (!(operand is OperandProperty property))
                    return false;
                if (property.PropertyName == "BudgetGroupId")
                {
                    field = "BudgetGroupCode";
                    return true;
                }
                if (property.PropertyName == "TagId")
                {
                    field = "TagCode";
                    return true;
                }
                return false;
            }
        }
    }
}
