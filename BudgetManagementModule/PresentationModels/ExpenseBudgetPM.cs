using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>
    /// Muhasebe Gider Bütçesi: tip 2 gider fişleri. Çift tıklama Erp_BudgetItem kartını açar.
    /// </summary>
    public class ExpenseBudgetPM : BudgetMatrixPMBase
    {
        public const string AccountList = "BudgetExpenseAccountList";

        public ExpenseBudgetPM(IContainerExtension container)
            : base(container)
        {
        }

        protected override string ScreenTitle => Text("Muhasebe Gider Bütçesi");

        protected override string AccountFilter => BudgetActualService.ExpenseAccountFilter;

        protected override string AccountListName => AccountList;

        protected override byte CDType => BudgetManagementConsts.CDTypeExpense;

        protected override bool ShowBudgetHeaders => true;

        protected override string ValidateLine(DataRow row)
        {
            string error = base.ValidateLine(row);
            if (error != null)
                return error;
            if (ToInt(row["ProjectId"]) <= 0)
                return Text("Bu satırda proje yok.");
            if (ToInt(row["CostCenterId"]) <= 0)
                return Text("Bu satırda masraf yeri yok.");
            return null;
        }

        /// <summary>
        /// Seçilen proje (ve varsa masraf yeri) için alt kırılımı olmayan 7xx hesaplardan eksik satırları ekler.
        /// </summary>
        public override void CreateSkeleton()
        {
            if (!ProjectFilterId.HasValue || ProjectFilterId.Value <= 0)
            {
                Warn(Text("İskelet için önce proje seçin."));
                return;
            }
            if (!CostCenterFilterId.HasValue || CostCenterFilterId.Value <= 0)
            {
                Warn(Text("İskelet için önce masraf yeri seçin."));
                return;
            }

            List<int> leafAccounts = LeafAccountIds();
            if (GroupFilterId.HasValue && GroupFilterId.Value > 0)
                leafAccounts = leafAccounts.Where(id => AccountMap.TryGetValue(id, out DataRow a) && ToInt(a["BudgetGroupId"]) == GroupFilterId.Value).ToList();

            if (leafAccounts.Count == 0)
            {
                Warn(Text("7xx hesap × masraf yeri × proje kombinasyonu bulunamadı."));
                return;
            }

            int added = AddSkeletonRows(leafAccounts.Select(id => Tuple.Create(id, CostCenterFilterId.Value, ProjectFilterId.Value, 0, (int)BudgetLineKind.Amount)));
            StatusText = string.Format(Text("{0} satır eklendi. Tutarları girip kaydedin."), added);
        }

        List<int> LeafAccountIds()
        {
            List<DataRow> accounts = AccountMap.Values.ToList();
            List<string> codes = accounts.Select(a => BudgetDb.Str(a["AccountCode"])).ToList();
            List<int> result = new List<int>();
            foreach (DataRow account in accounts)
            {
                string code = BudgetDb.Str(account["AccountCode"]);
                if (!BudgetCdTypeRules.IsExpenseBudgetAccount(code))
                    continue;
                bool hasChild = codes.Any(c => c.Length > code.Length && c.StartsWith(code, StringComparison.Ordinal));
                if (!hasChild)
                    result.Add(ToInt(account["RecId"]));
            }
            return result;
        }
    }
}
