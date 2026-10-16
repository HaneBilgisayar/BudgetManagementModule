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
    /// Çekirdek bütçe fişi (BudgetBO): muhasebe kartı hesabı ItemId'ye yazar; tip 2 ve 20 kayıtta AccountId ile eşlenir.
    /// Satır gelir/gider tipi hesaptan dolar. GL başlığına gider, GD başlığına gelir hesabı yazılmaz. Kişi sayısı negatif olamaz.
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

            List<DataRow> rows = items.Rows.Cast<DataRow>()
                .Where(r => r.RowState == DataRowState.Added || r.RowState == DataRowState.Modified)
                .ToList();
            if (rows.Count == 0)
                return;

            if (items.Columns.Contains("Pax"))
            {
                foreach (DataRow row in rows)
                {
                    if (!row.IsNull("Pax") && Convert.ToInt32(row["Pax"]) < 0)
                    {
                        BusinessObject.ErrorMessage = SLanguage.GetString("Kişi sayısı eksi olamaz.");
                        e.Cancel = true;
                        return;
                    }
                }
            }

            string budgetNo = header.Table.Columns.Contains("BudgetNo") && !header.IsNull("BudgetNo")
                ? Convert.ToString(header["BudgetNo"]).Trim()
                : string.Empty;
            bool incomeHeader = budgetNo.StartsWith("GL", StringComparison.OrdinalIgnoreCase);
            bool expenseHeader = budgetNo.StartsWith("GD", StringComparison.OrdinalIgnoreCase);
            if (incomeHeader || expenseHeader)
            {
                List<DataRow> current = items.Rows.Cast<DataRow>()
                    .Where(r => r.RowState != DataRowState.Deleted && r.RowState != DataRowState.Detached)
                    .ToList();
                Dictionary<int, string> headerCodes = LoadAccountCodes(current);
                foreach (DataRow row in current)
                {
                    int accountId = AccountOf(row);
                    if (accountId <= 0 || !headerCodes.TryGetValue(accountId, out string code))
                        continue;
                    if (incomeHeader && BudgetCdTypeRules.IsExpense7(code))
                    {
                        BusinessObject.ErrorMessage = string.Format(SLanguage.GetString("GL ile başlayan bütçe fişine gider hesabı yazılamaz. ({0})"), code);
                        e.Cancel = true;
                        return;
                    }
                    if (expenseHeader && BudgetCdTypeRules.IsIncome6(code))
                    {
                        BusinessObject.ErrorMessage = string.Format(SLanguage.GetString("GD ile başlayan bütçe fişine gelir hesabı yazılamaz. ({0})"), code);
                        e.Cancel = true;
                        return;
                    }
                }
            }

            if (budgetType != BudgetManagementConsts.GLAccountBudgetType)
                return;

            Dictionary<int, string> codes = LoadAccountCodes(rows);
            foreach (DataRow row in rows)
            {
                int accountId = AccountOf(row);
                if (accountId <= 0 || !codes.TryGetValue(accountId, out string code))
                    continue;

                byte? required = BudgetCdTypeRules.ForAccount(code);
                if (required == null)
                    continue;

                if (row.IsNull("CDType"))
                {
                    row["CDType"] = required.Value;
                    continue;
                }

                if (Convert.ToInt32(row["CDType"]) != required.Value)
                {
                    BusinessObject.ErrorMessage = string.Format(SLanguage.GetString("{0} hesabı için satır tipi {1} olmalıdır."), code, BudgetCdTypeRules.NameOf(required.Value));
                    e.Cancel = true;
                    return;
                }
            }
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
