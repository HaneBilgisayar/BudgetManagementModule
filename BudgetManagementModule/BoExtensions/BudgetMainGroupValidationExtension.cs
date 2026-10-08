using System.ComponentModel;
using System.Data;
using Sentez.Data.BusinessObjects;
using Sentez.Localization;

namespace BudgetManagementModule.BoExtensions
{
    public class BudgetMainGroupValidationExtension : BoExtensionBase
    {
        public BudgetMainGroupValidationExtension(BusinessObjectBase bo)
            : base(bo)
        {
        }

        protected override void OnBeforePost(object sender, CancelEventArgs e)
        {
            base.OnBeforePost(sender, e);
            if (e.Cancel || BusinessObject?.Data == null || !BusinessObject.Data.Tables.Contains("Erp_BudgetMainGroup"))
                return;

            foreach (DataRow row in BusinessObject.Data.Tables["Erp_BudgetMainGroup"].Rows)
            {
                if (row.RowState == DataRowState.Deleted || row.RowState == DataRowState.Unchanged || row.RowState == DataRowState.Detached)
                    continue;
                if (!row.IsNull("IsDeleted") && System.Convert.ToBoolean(row["IsDeleted"]))
                    continue;

                string message = null;
                if (row.IsNull("BudgetGroupCode") || string.IsNullOrWhiteSpace(row["BudgetGroupCode"].ToString())
                    || row.IsNull("BudgetGroupName") || string.IsNullOrWhiteSpace(row["BudgetGroupName"].ToString()))
                    message = SLanguage.GetString("Grup kodu/adı boş kayıt yapılamaz.");
                else if (row.IsNull("BudgetType"))
                    message = SLanguage.GetString("Bütçe tipi seçin.");
                else if (row.IsNull("CDType"))
                    message = SLanguage.GetString("Gelir / Gider seçin.");
                else if (IsNegative(row, "IncomeOrderNo") || IsNegative(row, "ExpenseOrderNo"))
                    message = SLanguage.GetString("Sıra no negatif olamaz.");

                if (message != null)
                {
                    BusinessObject.ErrorMessage = message;
                    e.Cancel = true;
                    return;
                }

                if (row.IsNull("CompanyId") && BusinessObject.ActiveSession?.ActiveCompany?.RecId != null)
                    row["CompanyId"] = BusinessObject.ActiveSession.ActiveCompany.RecId.Value;
            }
        }

        static bool IsNegative(DataRow row, string column)
        {
            return row.Table.Columns.Contains(column) && !row.IsNull(column) && System.Convert.ToInt64(row[column]) < 0;
        }
    }
}
