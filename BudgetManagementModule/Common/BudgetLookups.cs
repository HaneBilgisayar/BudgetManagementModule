using Sentez.Common.Utilities;
using Sentez.Data.Query;
using Sentez.Localization;

namespace BudgetManagementModule.Common
{
    public static class BudgetLookups
    {
        public const string MainGroupList = "BudgetMainGroupList";
        public const string CoverGroupList = "BudgetCoverGroupList";
        public const string BudgetTypeList = "BudgetModuleTypeList";
        public const string CDTypeList = "BudgetCDTypeList";
        public const string ProjectList = "BudgetProjectList";
        public const string WorkplaceList = "BudgetWorkplaceList";

        public static void Ensure(LookupList lists)
        {
            if (lists == null)
                return;

            int companyId = BudgetDb.CompanyId;

            if (!lists.Contains(MainGroupList))
            {
                lists.AddLookupList(new LookupListParam(MainGroupList, "Erp_BudgetMainGroup", "BudgetGroupName", "RecId",
                    new[]
                    {
                        new WhereField("Erp_BudgetMainGroup", "CompanyId", companyId, WhereCondition.Equal),
                        WhereField.GetIsDeletedRule("Erp_BudgetMainGroup")
                    },
                    EmptyLookupType.First));
            }

            if (!lists.Contains(CoverGroupList))
            {
                lists.AddLookupList(new LookupListParam(CoverGroupList, "Erp_BudgetMainGroup", "BudgetGroupName", "RecId",
                    new[]
                    {
                        new WhereField("Erp_BudgetMainGroup", "CompanyId", companyId, WhereCondition.Equal),
                        new WhereField("Erp_BudgetMainGroup", "BudgetType", BudgetManagementConsts.CoverBudgetType, WhereCondition.Equal),
                        WhereField.GetIsDeletedRule("Erp_BudgetMainGroup")
                    },
                    EmptyLookupType.First));
            }

            if (!lists.Contains(ProjectList))
            {
                lists.AddLookupList(new LookupListParam(ProjectList, "Erp_Project", "ProjectName", "RecId",
                    new[]
                    {
                        new WhereField("Erp_Project", "CompanyId", companyId, WhereCondition.Equal),
                        WhereField.GetIsDeletedRule("Erp_Project")
                    },
                    EmptyLookupType.First));
            }

            if (!lists.Contains(WorkplaceList))
            {
                lists.AddLookupList(new LookupListParam(WorkplaceList, "Erp_Workplace", "WorkplaceName", "RecId",
                    new[]
                    {
                        new WhereField("Erp_Workplace", "CompanyId", companyId, WhereCondition.Equal),
                        WhereField.GetIsDeletedRule("Erp_Workplace")
                    },
                    EmptyLookupType.First));
            }

            if (!lists.Contains(BudgetTypeList))
            {
                lists.AddLookupList(BudgetTypeList, "Display", typeof(string),
                    new object[]
                    {
                        SLanguage.GetString("Satış Bütçesi"),
                        SLanguage.GetString("Muhasebe Bütçesi"),
                        SLanguage.GetString("Döviz Kuru Bütçesi"),
                        SLanguage.GetString("Bütçe Kapak"),
                        SLanguage.GetString("Diğer")
                    },
                    "Value", typeof(short),
                    new object[]
                    {
                        BudgetManagementConsts.SalesBudgetType,
                        BudgetManagementConsts.GLAccountBudgetType,
                        BudgetManagementConsts.ForexBudgetType,
                        BudgetManagementConsts.CoverBudgetType,
                        BudgetManagementConsts.OtherBudgetType
                    });
            }

            if (!lists.Contains(CDTypeList))
            {
                lists.AddLookupList(CDTypeList, "Display", typeof(string),
                    new object[] { SLanguage.GetString("Gelir"), SLanguage.GetString("Gider") },
                    "Value", typeof(byte),
                    new object[] { BudgetManagementConsts.CDTypeIncome, BudgetManagementConsts.CDTypeExpense });
            }
        }

        public static void RefreshMainGroups(LookupList lists)
        {
            if (lists == null)
                return;
            if (lists.Contains(MainGroupList))
                lists.ClearValues(MainGroupList);
            if (lists.Contains(CoverGroupList))
                lists.ClearValues(CoverGroupList);
        }
    }
}
