using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Linq;
using BudgetManagementModule.Common;
using Sentez.Data.BusinessObjects;
using Sentez.Localization;

namespace BudgetManagementModule.BoExtensions
{
    /// <summary>
    /// Çekirdek bütçe fişi (BudgetBO): tip 2'de başlık ve satır CDType seçilir.
    /// İkisi de boşken satır yazılamaz. Boş satır başlıktan dolar. Gelir→6'lı, gider→7'li.
    /// </summary>
    public class BudgetItemRulesExtension : BoExtensionBase
    {
        public BudgetItemRulesExtension(BusinessObjectBase bo)
            : base(bo)
        {
        }

        protected override void OnBeforePost(object sender, CancelEventArgs e)
        {
            base.OnBeforePost(sender, e);
            if (e.Cancel || BusinessObject?.Data == null
                || !BusinessObject.Data.Tables.Contains("Erp_Budget") || !BusinessObject.Data.Tables.Contains("Erp_BudgetItem"))
                return;

            DataRow header = BusinessObject.Data.Tables["Erp_Budget"].Rows.Cast<DataRow>()
                .FirstOrDefault(r => r.RowState != DataRowState.Deleted && r.RowState != DataRowState.Detached);
            if (header == null || header.IsNull("BudgetType"))
                return;

            int budgetType = Convert.ToInt32(header["BudgetType"]);
            DataTable items = BusinessObject.Data.Tables["Erp_BudgetItem"];
            if (budgetType == BudgetManagementConsts.GLAccountBudgetType || budgetType == BudgetManagementConsts.ActualBudgetType)
            {
                foreach (DataRow row in items.Rows.Cast<DataRow>().Where(r => r.RowState != DataRowState.Deleted && r.RowState != DataRowState.Detached))
                    MirrorAccount(row);
            }

            List<DataRow> current = items.Rows.Cast<DataRow>()
                .Where(r => r.RowState != DataRowState.Deleted && r.RowState != DataRowState.Detached)
                .ToList();
            List<DataRow> dirty = current
                .Where(r => r.RowState == DataRowState.Added || r.RowState == DataRowState.Modified)
                .ToList();

            if (items.Columns.Contains("Pax"))
            {
                foreach (DataRow row in dirty)
                {
                    if (!row.IsNull("Pax") && Convert.ToInt32(row["Pax"]) < 0)
                    {
                        BusinessObject.ErrorMessage = SLanguage.GetString("Kişi sayısı eksi olamaz.");
                        e.Cancel = true;
                        return;
                    }
                }
            }

            if (budgetType != BudgetManagementConsts.GLAccountBudgetType)
                return;

            byte? headerSide = HeaderCdType(header);
            bool hasDirtyLines = dirty.Count > 0;
            bool hasAnyLines = current.Count > 0;

            bool itemHasSide = items.Columns.Contains("CDType");
            if (headerSide == null && hasDirtyLines && dirty.Any(row => !itemHasSide || row.IsNull("CDType")))
            {
                BusinessObject.ErrorMessage = SLanguage.GetString("Gelir / Gider tarafı seçilmeden satır yazılamaz.");
                e.Cancel = true;
                return;
            }

            Dictionary<int, string> codes = LoadAccountCodes(current);
            foreach (DataRow row in current)
            {
                byte? lineSide = itemHasSide && !row.IsNull("CDType")
                    ? LedgerBudgetSide.NormalizeNullable(row["CDType"])
                    : null;
                if (lineSide == null && headerSide != null && itemHasSide)
                {
                    row["CDType"] = headerSide.Value;
                    lineSide = headerSide;
                }
                if (lineSide == null)
                    continue;

                int accountId = AccountOf(row);
                if (accountId <= 0 || !codes.TryGetValue(accountId, out string code))
                    continue;

                if (lineSide.Value == LedgerBudgetSide.Income && BudgetCdTypeRules.IsExpense7(code))
                {
                    BusinessObject.ErrorMessage = string.Format(SLanguage.GetString("Gelir satırına gider hesabı yazılamaz. ({0})"), code);
                    e.Cancel = true;
                    return;
                }
                if (lineSide.Value == LedgerBudgetSide.Expense && BudgetCdTypeRules.IsIncome6(code))
                {
                    BusinessObject.ErrorMessage = string.Format(SLanguage.GetString("Gider satırına gelir hesabı yazılamaz. ({0})"), code);
                    e.Cancel = true;
                    return;
                }
            }

            // hasAnyLines unused warning avoid
            _ = hasAnyLines;
        }

        static byte? HeaderCdType(DataRow header)
        {
            if (!header.Table.Columns.Contains("CDType") || header.IsNull("CDType"))
                return null;
            return LedgerBudgetSide.NormalizeNullable(header["CDType"]);
        }

        static void MirrorAccount(DataRow row)
        {
            if (!row.Table.Columns.Contains("AccountId") || !row.Table.Columns.Contains("ItemId"))
                return;
            int accountId = row.IsNull("AccountId") ? 0 : Convert.ToInt32(row["AccountId"]);
            long itemId = row.IsNull("ItemId") ? 0L : Convert.ToInt64(row["ItemId"]);
            if (accountId <= 0 && itemId > 0 && itemId <= int.MaxValue)
                row["AccountId"] = Convert.ToInt32(itemId);
            else if (itemId <= 0 && accountId > 0)
                row["ItemId"] = accountId;
        }

        static int AccountOf(DataRow row)
        {
            if (row.Table.Columns.Contains("AccountId") && !row.IsNull("AccountId"))
                return Convert.ToInt32(row["AccountId"]);
            if (row.Table.Columns.Contains("ItemId") && !row.IsNull("ItemId"))
                return Convert.ToInt32(row["ItemId"]);
            return 0;
        }

        static Dictionary<int, string> LoadAccountCodes(IEnumerable<DataRow> rows)
        {
            Dictionary<int, string> codes = new Dictionary<int, string>();
            List<int> ids = rows.Select(AccountOf).Where(id => id > 0).Distinct().ToList();
            if (ids.Count == 0)
                return codes;

            string idList = string.Join(",", ids);
            DataTable table = BudgetDb.Query("Accounts", "SELECT RecId, AccountCode FROM Erp_GLAccount WITH (NOLOCK) WHERE RecId IN (" + idList + ")");
            foreach (DataRow row in table.Rows)
                codes[Convert.ToInt32(row["RecId"])] = Convert.ToString(row["AccountCode"]);
            return codes;
        }
    }
}
