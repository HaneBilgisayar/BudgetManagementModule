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
    /// Çekirdek bütçe fişi (BudgetBO): muhasebe bütçesinde satır gelir/gider tipini hesaptan doldurur ve uyumsuzluğu engeller;
    /// kişi sayısı negatif olamaz.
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
