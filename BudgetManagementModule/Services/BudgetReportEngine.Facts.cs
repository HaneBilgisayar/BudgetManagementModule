using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using BudgetManagementModule.Common;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    public static partial class BudgetReportEngine
    {
        sealed class FactRow
        {
            public short BudgetType;
            public byte? CdType;
            public string Measure;
            public int Month;
            public decimal Value;
            public string ServiceCode;
            public string ServiceName;
            public string ServiceReportCardCode;
            public string ServiceReportCardName;
            public string AccountCode;
            public string AccountName;
            public string AccountGroupCode;
            public string AccountGroupName;
            public byte? AccountSide;
            public string CostCenterCode;
            public string CostCenterName;
            public string MainGroupCode;
            public string MainGroupName;
            public string ProjectCode;
            public string AccountBudgetGroup;
            public string CostReportCardCode;
            public string CostReportCardName;
            public string ForexCode;
            public string AccountDigits;
            public long RecId;
        }

        sealed class FactBundle
        {
            public List<FactRow> Sales = new List<FactRow>();
            public List<FactRow> Income = new List<FactRow>();
            public List<FactRow> Expense = new List<FactRow>();
            public List<FactRow> Forex = new List<FactRow>();
        }

        static FactBundle LoadFacts(int companyId, int year, bool actual)
        {
            if (actual)
                return CachedLiveActual(companyId, year);

            FactBundle b = new FactBundle();
            string filter = BudgetWriter.ActiveBudgetFilter;
            string acct = BudgetManagementConsts.BudgetAccountExpr;
            short salesType = actual ? BudgetManagementConsts.SalesActualBudgetType : BudgetManagementConsts.SalesBudgetType;
            short glType = actual ? BudgetManagementConsts.ActualBudgetType : BudgetManagementConsts.GLAccountBudgetType;
            short forexType = actual ? BudgetManagementConsts.ForexActualBudgetType : BudgetManagementConsts.ForexBudgetType;
            string incomeSide = actual ? "ISNULL(i.CDType, 0) = 0" : LedgerBudgetSide.IncomeSql("b");
            string expenseSide = actual ? "ISNULL(i.CDType, 1) = 1" : LedgerBudgetSide.ExpenseSql("b");

            DataTable sales = BudgetDb.Query(actual ? "SalesActual" : "Sales", $@"
SELECT MONTH(i.StartDate) Mon, SUM(ISNULL(i.Quantity,0)) Qty,
  ISNULL(s.ServiceCode,N'') ServiceCode, ISNULL(s.ServiceName,N'') ServiceName,
  ISNULL(rc.BudgetGroupCode,N'') ReportCardCode, ISNULL(rc.BudgetGroupName,N'') ReportCardName
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
LEFT JOIN Erp_Service s WITH (NOLOCK) ON s.RecId = i.ItemId
LEFT JOIN Erp_BudgetMainGroup rc WITH (NOLOCK) ON rc.RecId = s.BudgetReportId AND ISNULL(rc.IsDeleted,0)=0
WHERE b.CompanyId=@C AND b.BudgetType={salesType}
  AND i.StartDate >= DATEFROMPARTS(@Y,1,1) AND i.StartDate < DATEFROMPARTS(@Y+1,1,1){filter}
GROUP BY MONTH(i.StartDate), ISNULL(s.ServiceCode,N''), ISNULL(s.ServiceName,N''), ISNULL(rc.BudgetGroupCode,N''), ISNULL(rc.BudgetGroupName,N'')",
                BudgetDb.Args("C", companyId, "Y", year));
            foreach (DataRow r in sales.Rows)
            {
                b.Sales.Add(new FactRow
                {
                    BudgetType = BudgetManagementConsts.SalesBudgetType,
                    Measure = BudgetReportMeasures.Quantity,
                    Month = BudgetDb.Int(r["Mon"]),
                    Value = BudgetDb.Dec(r["Qty"]),
                    ServiceCode = BudgetDb.Str(r["ServiceCode"]),
                    ServiceName = BudgetDb.Str(r["ServiceName"]),
                    ServiceReportCardCode = BudgetDb.Str(r["ReportCardCode"]),
                    ServiceReportCardName = BudgetDb.Str(r["ReportCardName"])
                });
            }

            DataTable income = BudgetDb.Query(actual ? "IncomeActual" : "Income", $@"
SELECT MONTH(i.StartDate) Mon, SUM(ISNULL(i.Amount,0)) Amt,
  ISNULL(a.AccountCode,N'') AccountCode, ISNULL(a.AccountName,N'') AccountName,
  ISNULL(mg.BudgetGroupCode,N'') GroupCode, ISNULL(mg.BudgetGroupName,N'') GroupName
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = {acct}
LEFT JOIN Erp_BudgetMainGroup mg WITH (NOLOCK) ON mg.RecId = a.BudgetGroupId AND ISNULL(mg.IsDeleted,0)=0
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId,0)
WHERE b.CompanyId=@C AND b.BudgetType={glType}
  AND {incomeSide}
  AND a.AccountCode >= N'6' AND a.AccountCode < N'7'
  AND ISNULL(p.ProjectCode,N'') <> N'" + BudgetManagementConsts.CanteenProjectCode + @"'
  AND i.StartDate >= DATEFROMPARTS(@Y,1,1) AND i.StartDate < DATEFROMPARTS(@Y+1,1,1){filter}
GROUP BY MONTH(i.StartDate), ISNULL(a.AccountCode,N''), ISNULL(a.AccountName,N''), ISNULL(mg.BudgetGroupCode,N''), ISNULL(mg.BudgetGroupName,N'')",
                BudgetDb.Args("C", companyId, "Y", year));
            foreach (DataRow r in income.Rows)
            {
                string code = BudgetDb.Str(r["AccountCode"]);
                byte? side = ResolveAccountSide(code);
                if (side == null)
                    continue;
                b.Income.Add(new FactRow
                {
                    BudgetType = BudgetManagementConsts.GLAccountBudgetType,
                    CdType = BudgetManagementConsts.CDTypeIncome,
                    Measure = BudgetReportMeasures.Amount,
                    Month = BudgetDb.Int(r["Mon"]),
                    Value = BudgetDb.Dec(r["Amt"]),
                    AccountCode = code,
                    AccountDigits = BudgetCdTypeRules.Digits(code),
                    AccountName = BudgetDb.Str(r["AccountName"]),
                    AccountGroupCode = BudgetDb.Str(r["GroupCode"]),
                    AccountGroupName = BudgetDb.Str(r["GroupName"]),
                    AccountSide = side
                });
            }

            DataTable expense = BudgetDb.Query(actual ? "ExpenseActual" : "Expense", $@"
SELECT MONTH(i.StartDate) Mon, SUM(ISNULL(i.Amount,0)) Amt,
  ISNULL(a.AccountCode,N'') AccountCode, ISNULL(a.AccountName,N'') AccountName,
  ISNULL(cc.CostCenterCode,N'') CostCenterCode, ISNULL(cc.CostCenterName,N'') CostCenterName,
  ISNULL(p.ProjectCode,N'') ProjectCode,
  CASE WHEN REPLACE(REPLACE(ISNULL(ag.BudgetGroupCode, N''), N'Ç', N'C'), N'ç', N'c') IN (N'GC33', N'GC34')
       THEN ISNULL(ag.BudgetGroupCode, N'') ELSE ISNULL(mg.BudgetGroupCode, N'') END GroupCode,
  CASE WHEN REPLACE(REPLACE(ISNULL(ag.BudgetGroupCode, N''), N'Ç', N'C'), N'ç', N'c') IN (N'GC33', N'GC34')
       THEN ISNULL(ag.BudgetGroupName, N'') ELSE ISNULL(mg.BudgetGroupName, N'') END GroupName,
  ISNULL(ag.BudgetGroupCode,N'') AccountBudgetGroup,
  ISNULL(rc.BudgetGroupCode,N'') ReportCardCode, ISNULL(rc.BudgetGroupName,N'') ReportCardName
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = {acct}
LEFT JOIN Erp_CostCenter cc WITH (NOLOCK) ON cc.RecId = i.CostCenterId
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId,0)
LEFT JOIN Erp_BudgetMainGroup mg WITH (NOLOCK) ON mg.RecId = COALESCE(NULLIF(cc.BudgetGroupId,0), NULLIF(a.BudgetGroupId,0)) AND ISNULL(mg.IsDeleted,0)=0
LEFT JOIN Erp_BudgetMainGroup ag WITH (NOLOCK) ON ag.RecId = NULLIF(a.BudgetGroupId,0) AND ISNULL(ag.IsDeleted,0)=0
LEFT JOIN Erp_BudgetMainGroup rc WITH (NOLOCK) ON rc.RecId = cc.BudgetReportId AND ISNULL(rc.IsDeleted,0)=0
WHERE b.CompanyId=@C AND b.BudgetType={glType}
  AND {expenseSide}
  AND a.AccountCode LIKE N'7%'
  AND ISNULL(p.ProjectCode,N'') <> N'" + BudgetManagementConsts.CanteenProjectCode + @"'
  AND i.StartDate >= DATEFROMPARTS(@Y,1,1) AND i.StartDate < DATEFROMPARTS(@Y+1,1,1){filter}
GROUP BY MONTH(i.StartDate), ISNULL(a.AccountCode,N''), ISNULL(a.AccountName,N''),
  ISNULL(cc.CostCenterCode,N''), ISNULL(cc.CostCenterName,N''), ISNULL(p.ProjectCode,N''),
  CASE WHEN REPLACE(REPLACE(ISNULL(ag.BudgetGroupCode, N''), N'Ç', N'C'), N'ç', N'c') IN (N'GC33', N'GC34')
       THEN ISNULL(ag.BudgetGroupCode, N'') ELSE ISNULL(mg.BudgetGroupCode, N'') END,
  CASE WHEN REPLACE(REPLACE(ISNULL(ag.BudgetGroupCode, N''), N'Ç', N'C'), N'ç', N'c') IN (N'GC33', N'GC34')
       THEN ISNULL(ag.BudgetGroupName, N'') ELSE ISNULL(mg.BudgetGroupName, N'') END,
  ISNULL(ag.BudgetGroupCode,N''),
  ISNULL(rc.BudgetGroupCode,N''), ISNULL(rc.BudgetGroupName,N'')",
                BudgetDb.Args("C", companyId, "Y", year));
            foreach (DataRow r in expense.Rows)
            {
                string code = BudgetDb.Str(r["AccountCode"]);
                b.Expense.Add(new FactRow
                {
                    BudgetType = BudgetManagementConsts.GLAccountBudgetType,
                    CdType = BudgetManagementConsts.CDTypeExpense,
                    Measure = BudgetReportMeasures.Amount,
                    Month = BudgetDb.Int(r["Mon"]),
                    Value = BudgetDb.Dec(r["Amt"]),
                    AccountCode = code,
                    AccountDigits = BudgetCdTypeRules.Digits(code),
                    AccountName = BudgetDb.Str(r["AccountName"]),
                    CostCenterCode = BudgetDb.Str(r["CostCenterCode"]),
                    CostCenterName = BudgetDb.Str(r["CostCenterName"]),
                    ProjectCode = BudgetDb.Str(r["ProjectCode"]),
                    MainGroupCode = BudgetDb.Str(r["GroupCode"]),
                    MainGroupName = BudgetDb.Str(r["GroupName"]),
                    AccountBudgetGroup = BudgetDb.Str(r["AccountBudgetGroup"]),
                    CostReportCardCode = BudgetDb.Str(r["ReportCardCode"]),
                    CostReportCardName = BudgetDb.Str(r["ReportCardName"])
                });
            }

            DataTable forex = BudgetDb.Query(actual ? "ForexActual" : "Forex", $@"
SELECT MONTH(i.StartDate) Mon, i.RecId, ISNULL(i.ForexRate,0) Rate, ISNULL(f.ForexCode,N'') ForexCode
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
LEFT JOIN Meta_Forex f WITH (NOLOCK) ON f.RecId = i.ForexId
WHERE b.CompanyId=@C AND b.BudgetType={forexType}
  AND i.StartDate >= DATEFROMPARTS(@Y,1,1) AND i.StartDate < DATEFROMPARTS(@Y+1,1,1){filter}
ORDER BY MONTH(i.StartDate), i.RecId",
                BudgetDb.Args("C", companyId, "Y", year));
            Dictionary<string, FactRow> lastFx = new Dictionary<string, FactRow>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow r in forex.Rows)
            {
                string code = BudgetDb.Str(r["ForexCode"]);
                int mon = BudgetDb.Int(r["Mon"]);
                string key = code + "|" + mon;
                lastFx[key] = new FactRow
                {
                    BudgetType = BudgetManagementConsts.ForexBudgetType,
                    Measure = BudgetReportMeasures.ForexRate,
                    Month = mon,
                    Value = BudgetDb.Dec(r["Rate"]),
                    ForexCode = code,
                    RecId = Convert.ToInt64(r["RecId"])
                };
            }
            b.Forex.AddRange(lastFx.Values);
            return b;
        }
    }
}
