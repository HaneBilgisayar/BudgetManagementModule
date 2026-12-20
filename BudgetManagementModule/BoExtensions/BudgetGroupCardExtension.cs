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
    /// Hesap kartında Masraf yeri, Proje, Bütçe Grup ve Yansıtma Tanımı onay durumu 1 iken zorunludur.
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
                if (row.RowState == DataRowState.Deleted || row.RowState == DataRowState.Detached)
                    continue;
                bool accountCard = baseTable == "Erp_GLAccount";
                if (accountCard)
                {
                    if (!GLAccountRequiredFields.CardChanged(BusinessObject, row))
                        continue;
                    if (GLAccountRequiredFields.RequiresCheck(row))
                    {
                        string missing = GLAccountRequiredFields.MissingMessage(BusinessObject, row);
                        if (missing != null)
                        {
                            BusinessObject.ErrorMessage = missing;
                            e.Cancel = true;
                            return;
                        }
                    }
                }
                else if (row.RowState == DataRowState.Unchanged)
                    continue;

                if (!accountCard && table.Columns.Contains("AccountCode") && IsEmptyGroup(row))
                {
                    string emptyCode = Convert.ToString(row["AccountCode"]);
                    if (BudgetCdTypeRules.IsBudgetPrefixAccount(emptyCode))
                    {
                        BusinessObject.ErrorMessage = SLanguage.GetString("Bu hesap kodu bütçe gelir veya gider önekine uyuyor. Bütçe grubu boş olduğu için kayıt yapılmadı.");
                        e.Cancel = true;
                        return;
                    }
                }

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

        static bool IsEmptyGroup(DataRow row)
        {
            if (row.IsNull("BudgetGroupId"))
                return true;
            return Convert.ToInt32(row["BudgetGroupId"]) <= 0;
        }
    }
}
