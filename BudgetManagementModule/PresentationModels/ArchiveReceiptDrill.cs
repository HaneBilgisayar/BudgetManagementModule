using System;
using System.Data;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using Sentez.Localization;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Ana grup satırından, o grubun güncel fiili ile kapanmış fiili tutmayan fişlerini Live listede açar.</summary>
    static class ArchiveReceiptDrill
    {
        public static void Open(DataRow row, long closeId, Action<string> warn, Action<string> info, short securityId)
        {
            if (row == null)
                return;
            string group = BudgetDb.Str(row.Table.Columns.Contains("GroupCode") ? row["GroupCode"] : null);
            string label = BudgetDb.Str(row.Table.Columns.Contains("Label") ? row["Label"] : null);
            if (string.IsNullOrWhiteSpace(group))
            {
                warn?.Invoke(SLanguage.GetString("Bu satır bir ana grup değil. Fiş listesi ana grup satırında açılır."));
                return;
            }
            if (closeId <= 0)
            {
                warn?.Invoke(SLanguage.GetString("Kapanış seçilmedi."));
                return;
            }
            DataTable table;
            try
            {
                table = PeriodCloseStore.GroupReceipts(BudgetDb.CompanyId, closeId, group);
            }
            catch (Exception ex)
            {
                warn?.Invoke(ex.Message);
                return;
            }
            if (table == null || table.Rows.Count == 0)
            {
                info?.Invoke(SLanguage.GetString("Bu grupta güncel fiili ile kapanmış fiili aynı. Farklı fiş yok."));
                return;
            }
            string title = string.IsNullOrWhiteSpace(label) ? group : group + " " + label;
            title = title + " — " + SLanguage.GetString("farklı fişler");
            ArchiveGroupReceiptPM.Remember(closeId, group, title);
            if (ArchiveGroupReceiptPM.RefreshOpen())
                return;
            try
            {
                ArchiveGroupReceiptPM.OpenScreen(title, securityId);
            }
            catch (Exception ex)
            {
                warn?.Invoke(ex.Message);
            }
        }
    }
}
