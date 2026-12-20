using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using Sentez.Common.PresentationModels;
using Sentez.Common.Utilities;
using System;
using System.Collections.Generic;
using System.Data;
using DevExpress.Xpf.Editors;
using DevExpress.Xpf.Editors.Settings;
using DevExpress.Xpf.Grid;

namespace BudgetManagementModule.PresentationModels
{
    public partial class BudgetManagementParameterPM : PMDesktop
    {

        const string CoverFieldGroupListName = "CoverFieldGroupList";
        List<CoverPick> _budgetCoverPicks = new List<CoverPick>();
        List<CoverPick> _actualCoverPicks = new List<CoverPick>();
        readonly Dictionary<string, DataTable> _coverChoiceTables = new Dictionary<string, DataTable>(StringComparer.Ordinal);

        sealed class CoverPick
        {
            public string Code;
            public string Text;
            public string Group;
            public int Order;
        }

        void SetCoverFieldLookup(string name, DataTable table, bool includeCostCodes, string labelColumn, DataTable extraTitles)
        {
            if (Lists == null)
                return;
            List<CoverPick> picks = new List<CoverPick>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            seen.Add("");
            if (table != null)
            {
                foreach (DataRow row in CurrentRows(table))
                {
                    if (CoverHeaderRow(row))
                        continue;
                    TakeCoverPick(picks, seen, Cell(row, "Code"), Cell(row, labelColumn));
                }
            }
            if (includeCostCodes && _coverFields != null)
            {
                foreach (DataRow row in CurrentRows(_coverFields))
                {
                    if (!string.Equals(Cell(row, "Marker"), "MASRAFYERİ", StringComparison.OrdinalIgnoreCase))
                        continue;
                    TakeCoverPick(picks, seen, Cell(row, "Code"), Cell(row, "Name"));
                }
            }
            if (extraTitles != null)
            {
                foreach (DataRow row in CurrentRows(extraTitles))
                    TakeCoverPick(picks, seen, Cell(row, "Code"), Cell(row, "Title"));
            }
            if (_coverFields != null)
            {
                foreach (DataRow row in CurrentRows(_coverFields))
                {
                    string code = Cell(row, "Code");
                    string label = Cell(row, "Name");
                    if (!StatementLine(code, label))
                        continue;
                    TakeCoverPick(picks, seen, code, label);
                }
            }
            AddFormulaPicks(picks, seen);
            picks.Sort(CompareCoverPick);
            if (name == "BudgetCoverFieldList")
                _budgetCoverPicks = picks;
            else if (name == "ActualCoverFieldList")
                _actualCoverPicks = picks;
            DataTable choices;
            if (!_coverChoiceTables.TryGetValue(name, out choices))
            {
                choices = new DataTable();
                choices.Columns.Add("Display", typeof(string));
                choices.Columns.Add("Value", typeof(string));
                choices.Columns.Add("Group", typeof(string));
                _coverChoiceTables[name] = choices;
            }
            choices.BeginLoadData();
            choices.Rows.Clear();
            choices.Rows.Add("", "", "");
            List<string> displays = new List<string>();
            List<string> values = new List<string>();
            displays.Add("");
            values.Add("");
            foreach (CoverPick pick in picks)
            {
                choices.Rows.Add(pick.Text, pick.Code, pick.Group ?? "");
                displays.Add(pick.Text);
                values.Add(pick.Code);
            }
            choices.EndLoadData();
            if (Lists.Contains(name))
                Lists.ClearValues(name);
            Lists.AddLookupList(name, "Display", typeof(string), displays.ToArray(), "Value", typeof(string), values.ToArray());
        }

        void AddFormulaPicks(List<CoverPick> picks, HashSet<string> seen)
        {
            if (_formulas != null)
            {
                foreach (DataRow row in CurrentRows(_formulas))
                    TakeCoverPick(picks, seen, Cell(row, "Code"), Cell(row, "Name"));
            }
            foreach (CoverRowXml.Row line in CatalogFormulas())
                TakeCoverPick(picks, seen, line.Code, line.Name);
            foreach (BudgetReportFormulaSeed.Row line in BudgetReportFormulaSeed.Defaults)
            {
                if (line == null)
                    continue;
                TakeCoverPick(picks, seen, line.Code, line.Name);
            }
        }

        void EnsureCoverFieldGroupList()
        {
            if (Lists == null || Lists.Contains(CoverFieldGroupListName))
                return;
            Lists.AddLookupList(CoverFieldGroupListName, "Display", typeof(string),
                new object[] { "Başlık Alanları", "Gelirler", "Giderler", "Toplamlar" },
                "Value", typeof(string),
                new object[] { "Baslik", "Gelir", "Gider", "Toplam" });
        }

        static string NormalizeGroup(string group)
        {
            if (string.Equals(group, "Baslik", StringComparison.OrdinalIgnoreCase) || string.Equals(group, "Başlık Alanları", StringComparison.OrdinalIgnoreCase))
                return "Baslik";
            if (string.Equals(group, "Gelir", StringComparison.OrdinalIgnoreCase) || string.Equals(group, "Gelirler", StringComparison.OrdinalIgnoreCase))
                return "Gelir";
            if (string.Equals(group, "Gider", StringComparison.OrdinalIgnoreCase) || string.Equals(group, "Giderler", StringComparison.OrdinalIgnoreCase))
                return "Gider";
            if (string.Equals(group, "Toplam", StringComparison.OrdinalIgnoreCase) || string.Equals(group, "Toplamlar", StringComparison.OrdinalIgnoreCase))
                return "Toplam";
            return group ?? "";
        }

        DataTable CoverChoiceTable(string name)
        {
            if (string.IsNullOrEmpty(name))
                return null;
            DataTable table;
            return _coverChoiceTables.TryGetValue(name, out table) ? table : null;
        }

        bool CoverChoiceInGroup(string fieldName, string code, string group)
        {
            if (code.Length == 0)
                return true;
            List<CoverPick> picks = fieldName == "ActualField" ? _actualCoverPicks : _budgetCoverPicks;
            if (picks == null)
                return false;
            foreach (CoverPick pick in picks)
            {
                if (!string.Equals(pick.Code, code, StringComparison.OrdinalIgnoreCase))
                    continue;
                return string.Equals(pick.Group, group, StringComparison.Ordinal);
            }
            return false;
        }

        void RestoreCoverChoices(GridColumn column)
        {
            if (column == null || Lists == null)
                return;
            string listName = column.FieldName == "ActualField" ? "ActualCoverFieldList" : column.FieldName == "BudgetField" ? "BudgetCoverFieldList" : null;
            DataTable choices = CoverChoiceTable(listName);
            if (choices == null)
                return;
            ComboBoxEditSettings combo = column.EditSettings as ComboBoxEditSettings;
            if (combo == null)
            {
                combo = new ComboBoxEditSettings();
                column.EditSettings = combo;
            }
            if (!ReferenceEquals(combo.ItemsSource, choices))
                combo.ItemsSource = choices;
            combo.DisplayMember = "Display";
            combo.ValueMember = "Value";
            combo.IsTextEditable = column.FieldName == "ActualField";
        }

        static void TakeCoverPick(List<CoverPick> picks, HashSet<string> seen, string code, string label)
        {
            if (code.Length == 0 || !seen.Add(code))
                return;
            if (string.Equals(code, "GELIR_HDR", StringComparison.OrdinalIgnoreCase) || string.Equals(code, "GIDER_HDR", StringComparison.OrdinalIgnoreCase))
                return;
            string group = CoverListGroup(code, label);
            picks.Add(new CoverPick
            {
                Code = code,
                Text = label.Length == 0 ? code : code + " — " + label,
                Group = group,
                Order = CoverListOrder(group, code)
            });
        }

        static bool CoverHeaderRow(DataRow row)
        {
            if (row == null || !row.Table.Columns.Contains("Kind"))
                return false;
            return string.Equals(Cell(row, "Kind"), BudgetReportLineKinds.Header, StringComparison.OrdinalIgnoreCase);
        }

        static string CoverListGroup(string code, string name)
        {
            if (HeadingCode(code))
                return "Baslik";
            if (CoverRowTitle.PageOf(code) == "Gelir")
                return "Gelir";
            if (TotalCode(code, name))
                return "Toplam";
            return "Gider";
        }

        static bool HeadingCode(string code)
        {
            if (CoverRowTitle.PageOf(code) == "Baslik")
                return true;
            return string.Equals(code, "EUR", StringComparison.OrdinalIgnoreCase)
                || string.Equals(code, "Aylık Yıkama KG", StringComparison.OrdinalIgnoreCase)
                || string.Equals(code, "Aylık Yıkama Kg", StringComparison.OrdinalIgnoreCase);
        }

        static bool TotalCode(string code, string name)
        {
            if (code.EndsWith("TOP", StringComparison.OrdinalIgnoreCase))
                return true;
            if ((name ?? "").IndexOf("Toplam", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            return FormulaRank(code) >= 0;
        }

        static int CoverListOrder(string group, string code)
        {
            if (group == "Baslik")
            {
                if (string.Equals(code, "TONAJ", StringComparison.OrdinalIgnoreCase) || string.Equals(code, "Aylık Yıkama KG", StringComparison.OrdinalIgnoreCase) || string.Equals(code, "Aylık Yıkama Kg", StringComparison.OrdinalIgnoreCase))
                    return 0;
                return 1;
            }
            if (group == "Gelir")
            {
                int gl = NumberSuffix(code, "GL");
                if (gl >= 0)
                    return 1000 + gl;
                int gd = NumberSuffix(code, "GD");
                if (gd >= 0)
                    return 2000 + gd;
                return 9000;
            }
            if (group == "Toplam")
            {
                int rank = FormulaRank(code);
                return rank >= 0 ? rank : 10000;
            }
            if (code.StartsWith("KP", StringComparison.OrdinalIgnoreCase))
                return 1000;
            if (code.StartsWith("GÇ", StringComparison.OrdinalIgnoreCase) || code.StartsWith("GC", StringComparison.OrdinalIgnoreCase))
                return 2000;
            if (code.Length > 0 && char.IsDigit(code[0]))
                return 3000;
            return 1500;
        }

        static int CompareCoverPick(CoverPick left, CoverPick right)
        {
            int group = CoverGroupRank(left.Group).CompareTo(CoverGroupRank(right.Group));
            if (group != 0)
                return group;
            int order = left.Order.CompareTo(right.Order);
            if (order != 0)
                return order;
            return string.Compare(left.Code, right.Code, StringComparison.OrdinalIgnoreCase);
        }

        static int CoverGroupRank(string group)
        {
            if (group == "Baslik")
                return 0;
            if (group == "Gelir")
                return 1;
            if (group == "Gider")
                return 2;
            return 3;
        }

        static int NumberSuffix(string code, string prefix)
        {
            if (code.Length <= prefix.Length || !code.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return -1;
            int number = 0;
            for (int i = prefix.Length; i < code.Length; i++)
            {
                if (!char.IsDigit(code[i]))
                    return -1;
                number = number * 10 + (code[i] - '0');
            }
            return number;
        }
    }
}
