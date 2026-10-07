using System;
using System.ComponentModel;
using System.Data;
using BudgetManagementModule.Common;
using Sentez.Data.BusinessObjects;
using Sentez.Localization;

namespace BudgetManagementModule.BoExtensions
{
    /// <summary>
    /// Hesap ve masraf yeri kartlarında "Bütçe Grubu" alanı: grubun gelir/gider tipi hesap koduyla uyumlu olmalıdır.
    /// </summary>
    public class BudgetGroupCardExtension : BoExtensionBase
    {
        public BudgetGroupCardExtension(BusinessObjectBase bo)
            : base(bo)
        {
        }

        protected override void OnBeforePost(object sender, CancelEventArgs e)
        {
            base.OnBeforePost(sender, e);
            if (e.Cancel || BusinessObject?.Data == null)
                return;

            string baseTable = BusinessObject.BaseTable;
            if (string.IsNullOrEmpty(baseTable) || !BusinessObject.Data.Tables.Contains(baseTable))
                return;

            DataTable table = BusinessObject.Data.Tables[baseTable];
            if (!table.Columns.Contains("BudgetGroupId"))
                return;

            foreach (DataRow row in table.Rows)
            {
                if (row.RowState == DataRowState.Deleted || row.RowState == DataRowState.Unchanged || row.RowState == DataRowState.Detached)
                    continue;
                if (row.IsNull("BudgetGroupId"))
                    continue;

                int groupId = Convert.ToInt32(row["BudgetGroupId"]);
                DataTable group = BudgetDb.Query("BudgetGroup",
                    "SELECT RecId, CDType, ISNULL(InUse, 0) AS InUse FROM Erp_BudgetMainGroup WITH (NOLOCK) WHERE RecId = @RecId AND ISNULL(IsDeleted, 0) = 0",
                    BudgetDb.Args("RecId", groupId));
                if (group.Rows.Count == 0)
                {
                    BusinessObject.ErrorMessage = SLanguage.GetString("Seçilen bütçe ana grubu bulunamadı.");
                    e.Cancel = true;
                    return;
                }

                if (baseTable == "Erp_GLAccount" && table.Columns.Contains("AccountCode") && !group.Rows[0].IsNull("CDType"))
                {
                    string accountCode = Convert.ToString(row["AccountCode"]);
                    int cdType = Convert.ToInt32(group.Rows[0]["CDType"]);
                    if (!BudgetCdTypeRules.Matches(accountCode, cdType))
                    {
                        BusinessObject.ErrorMessage = BudgetCdTypeRules.RejectMessage(accountCode, cdType);
                        e.Cancel = true;
                        return;
                    }
                }
            }
        }
    }
}
