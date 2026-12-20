using System;
using System.Collections.Generic;
using System.Data;
using Sentez.Data.BusinessObjects;
using Sentez.Localization;

namespace BudgetManagementModule.Common
{
    /// <summary>
    /// Hesap kartı kaydında Masraf yeri, Proje, Bütçe Grup ve Yansıtma Tanımı.
    /// Onay durumu 0 ise kontrol yok, 1 ise kontrol vardır.
    /// </summary>
    public static class GLAccountRequiredFields
    {
        const int MinExpenseLevel = 5;

        public static bool RequiresCheck(DataRow row)
        {
            if (row == null || row.Table == null || !row.Table.Columns.Contains("IsApproved"))
                return true;
            return IsApproved(row["IsApproved"]);
        }

        public static bool IsApproved(object value)
        {
            if (value == null || value == DBNull.Value)
                return false;
            if (value is bool flag)
                return flag;
            if (value is byte || value is short || value is int || value is long)
                return Convert.ToInt32(value) == 1;
            string text = Convert.ToString(value);
            if (bool.TryParse(text, out bool parsed))
                return parsed;
            return int.TryParse(text, out int number) && number == 1;
        }

        public static int AccountLevel(string accountCode)
        {
            if (string.IsNullOrWhiteSpace(accountCode))
                return 0;
            return accountCode.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Length;
        }

        public static bool NeedsExpenseDetails(string accountCode)
        {
            return BudgetCdTypeRules.IsExpenseBudgetAccount(accountCode) && AccountLevel(accountCode) >= MinExpenseLevel;
        }

        public static bool CardChanged(BusinessObjectBase bo, DataRow row)
        {
            if (row != null && row.RowState != DataRowState.Deleted && row.RowState != DataRowState.Unchanged && row.RowState != DataRowState.Detached)
                return true;
            if (bo?.Data == null)
                return false;
            return TableChanged(bo.Data, "Erp_GLAccountDimension") || TableChanged(bo.Data, "Erp_OzgorkeyGLAccountReflect");
        }

        public static string MissingMessage(BusinessObjectBase bo, DataRow row)
        {
            if (row == null || !row.Table.Columns.Contains("AccountCode"))
                return null;
            string accountCode = Convert.ToString(row["AccountCode"]);
            List<string> missing = Missing(bo, row, accountCode);
            if (missing.Count == 0)
                return null;
            if (missing.Count == 1 && missing[0] == SLanguage.GetString("Bütçe Grup"))
                return SLanguage.GetString("Bu hesap kodu bütçe gelir veya gider önekine uyuyor. Bütçe grubu boş olduğu için kayıt yapılmadı.");
            return string.Format(SLanguage.GetString("{0} hesabı onaylıdır. Kayıt için şu alanlar doldurulmalıdır:"), accountCode)
                + Environment.NewLine + "- " + string.Join(Environment.NewLine + "- ", missing);
        }

        static List<string> Missing(BusinessObjectBase bo, DataRow row, string accountCode)
        {
            List<string> missing = new List<string>();
            bool expenseDetails = NeedsExpenseDetails(accountCode) && !HasSubAccount(row, accountCode);
            if (expenseDetails)
            {
                if (!HasDimension(bo, row, 1, "CostCenterId"))
                    missing.Add(SLanguage.GetString("Masraf yeri"));
                if (!HasDimension(bo, row, 2, "ProjectId"))
                    missing.Add(SLanguage.GetString("Proje"));
            }
            if (BudgetCdTypeRules.IsBudgetPrefixAccount(accountCode) && IsEmptyId(row.Table.Columns.Contains("BudgetGroupId") ? row["BudgetGroupId"] : null))
                missing.Add(SLanguage.GetString("Bütçe Grup"));
            if (expenseDetails && !HasReflectDefinition(bo, row))
                missing.Add(SLanguage.GetString("Yansıtma Tanımı"));
            return missing;
        }

        static bool HasSubAccount(DataRow row, string accountCode)
        {
            if (row.RowState == DataRowState.Added || !row.Table.Columns.Contains("CompanyId") || row.IsNull("CompanyId"))
                return false;
            string prefix = (accountCode ?? string.Empty).Trim();
            if (prefix.Length == 0)
                return false;
            DataTable found = BudgetDb.Query("GLAccountSub",
                "SELECT TOP 1 RecId FROM Erp_GLAccount WITH (NOLOCK) WHERE CompanyId = @CompanyId AND ISNULL(IsDeleted, 0) = 0 AND AccountCode LIKE @Prefix",
                BudgetDb.Args("CompanyId", Convert.ToInt32(row["CompanyId"]), "Prefix", prefix + " %"));
            return found.Rows.Count > 0;
        }

        static bool HasDimension(BusinessObjectBase bo, DataRow row, int type, string idColumn)
        {
            if (bo?.Data != null && bo.Data.Tables.Contains("Erp_GLAccountDimension"))
                return HasLink(bo.Data.Tables["Erp_GLAccountDimension"], type, idColumn);
            int accountId = AccountId(row);
            if (accountId <= 0 || !TableExists("Erp_GLAccountDimension"))
                return false;
            DataTable found = BudgetDb.Query("GLAccountDimension",
                "SELECT TOP 1 RecId FROM Erp_GLAccountDimension WITH (NOLOCK) WHERE GLAccountId = @AccountId AND Type = @Type AND ISNULL(InUse, 1) = 1 AND ISNULL(IsDeleted, 0) = 0 AND ISNULL(" + idColumn + ", 0) <> 0",
                BudgetDb.Args("AccountId", accountId, "Type", type));
            return found.Rows.Count > 0;
        }

        static bool HasReflectDefinition(BusinessObjectBase bo, DataRow row)
        {
            if (bo?.Data != null && bo.Data.Tables.Contains("Erp_OzgorkeyGLAccountReflect"))
                return HasReflectRow(bo.Data.Tables["Erp_OzgorkeyGLAccountReflect"]);
            int accountId = AccountId(row);
            if (accountId <= 0 || !TableExists("Erp_OzgorkeyGLAccountReflect"))
                return true;
            DataTable found = BudgetDb.Query("GLAccountReflect",
                "SELECT TOP 1 RecId FROM Erp_OzgorkeyGLAccountReflect WITH (NOLOCK) WHERE GLAccountId = @AccountId AND ISNULL(InUse, 1) = 1 AND ISNULL(IsDeleted, 0) = 0 AND ISNULL(BalanceAccountId, 0) <> 0 AND ISNULL(ReflectAccountId, 0) <> 0",
                BudgetDb.Args("AccountId", accountId));
            return found.Rows.Count > 0;
        }

        static bool HasLink(DataTable table, int type, string idColumn)
        {
            if (table == null || !table.Columns.Contains(idColumn))
                return false;
            foreach (DataRow link in table.Rows)
            {
                if (link.RowState == DataRowState.Deleted || link.RowState == DataRowState.Detached)
                    continue;
                if (table.Columns.Contains("Type") && !link.IsNull("Type") && Convert.ToInt32(link["Type"]) != type)
                    continue;
                if (table.Columns.Contains("InUse") && !link.IsNull("InUse") && !Convert.ToBoolean(link["InUse"]))
                    continue;
                if (!IsEmptyId(link[idColumn]))
                    return true;
            }
            return false;
        }

        static bool HasReflectRow(DataTable table)
        {
            if (table == null || !table.Columns.Contains("BalanceAccountId") || !table.Columns.Contains("ReflectAccountId"))
                return true;
            foreach (DataRow link in table.Rows)
            {
                if (link.RowState == DataRowState.Deleted || link.RowState == DataRowState.Detached)
                    continue;
                if (table.Columns.Contains("InUse") && !link.IsNull("InUse") && !Convert.ToBoolean(link["InUse"]))
                    continue;
                if (!IsEmptyId(link["BalanceAccountId"]) && !IsEmptyId(link["ReflectAccountId"]))
                    return true;
            }
            return false;
        }

        static bool TableChanged(DataSet data, string tableName)
        {
            if (data == null || !data.Tables.Contains(tableName))
                return false;
            foreach (DataRow row in data.Tables[tableName].Rows)
            {
                if (row.RowState == DataRowState.Added || row.RowState == DataRowState.Modified || row.RowState == DataRowState.Deleted)
                    return true;
            }
            return false;
        }

        static bool TableExists(string tableName)
        {
            object value = BudgetDb.Scalar("SELECT OBJECT_ID(@Name, N'U')", BudgetDb.Args("Name", "dbo." + tableName));
            return value != null && value != DBNull.Value;
        }

        static int AccountId(DataRow row)
        {
            if (row == null || !row.Table.Columns.Contains("RecId") || row.IsNull("RecId"))
                return 0;
            return Convert.ToInt32(row["RecId"]);
        }

        static bool IsEmptyId(object value)
        {
            if (value == null || value == DBNull.Value)
                return true;
            return Convert.ToInt32(value) <= 0;
        }
    }
}
