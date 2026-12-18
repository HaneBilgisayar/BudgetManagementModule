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
        /// <summary>
        /// Fiili, hazır kümeden okunur. Tonaj ItemType 1, gelir 2, gider 3, kur 4.
        /// </summary>
        static FactBundle LoadLiveActual(int companyId, int year)
        {
            FactBundle bundle = new FactBundle();
            Dictionary<string, object> yearArgs = BudgetDb.Args("C", companyId, "Y", year);
            LoadLiveSales(bundle, yearArgs);
            LoadLiveLedger(bundle, yearArgs, true);
            LoadLiveLedger(bundle, yearArgs, false);
            LoadLiveForex(bundle, yearArgs);
            return bundle;
        }

        static void LoadLiveSales(FactBundle bundle, Dictionary<string, object> yearArgs)
        {
            Dictionary<string, object> args = new Dictionary<string, object>(yearArgs)
            {
                ["TradingGroup"] = BudgetSettings.InvoiceTonnageTradingGroupId
            };
            DataTable sales = BudgetDb.Query("SalesLive", @"
SELECT i.FiscalMonth Mon, SUM(ISNULL(i.Quantity, 0)) Qty,
  ISNULL(i.ServiceCode, N'') ServiceCode, ISNULL(i.ServiceName, N'') ServiceName,
  ISNULL(rc.BudgetGroupCode, N'') ReportCardCode, ISNULL(rc.BudgetGroupName, N'') ReportCardName
FROM Erp_BudgetActualItem i WITH (NOLOCK)
INNER JOIN Erp_BudgetActual a WITH (NOLOCK) ON a.RecId = i.BudgetActualId
INNER JOIN Erp_CurrentAccount c WITH (NOLOCK) ON c.RecId = i.CurrentAccountId
LEFT JOIN Erp_BudgetMainGroup rc WITH (NOLOCK) ON rc.RecId = i.BudgetReportId AND ISNULL(rc.IsDeleted, 0) = 0
WHERE a.CompanyId = @C AND a.FiscalYear = @Y AND i.ItemType = " + BudgetManagementConsts.ActualItemTonnage + @"
  AND ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1 AND ISNULL(i.IsDeleted, 0) = 0
  AND ISNULL(c.TradingGroupId, 0) = @TradingGroup
GROUP BY i.FiscalMonth, ISNULL(i.ServiceCode, N''), ISNULL(i.ServiceName, N''), ISNULL(rc.BudgetGroupCode, N''), ISNULL(rc.BudgetGroupName, N'')", args);
            foreach (DataRow row in sales.Rows)
            {
                bundle.Sales.Add(new FactRow
                {
                    BudgetType = BudgetManagementConsts.SalesBudgetType,
                    Measure = BudgetReportMeasures.Quantity,
                    Month = BudgetDb.Int(row["Mon"]),
                    Value = BudgetDb.Dec(row["Qty"]),
                    ServiceCode = BudgetDb.Str(row["ServiceCode"]),
                    ServiceName = BudgetDb.Str(row["ServiceName"]),
                    ServiceReportCardCode = BudgetDb.Str(row["ReportCardCode"]),
                    ServiceReportCardName = BudgetDb.Str(row["ReportCardName"])
                });
            }
        }

        static void LoadLiveLedger(FactBundle bundle, Dictionary<string, object> yearArgs, bool income)
        {
            string amount = income
                ? "SUM(ISNULL(gi.Credit, 0) - ISNULL(gi.Debit, 0))"
                : "SUM(ISNULL(gi.Debit, 0) - ISNULL(gi.Credit, 0))";
            string accountFilter = income ? BudgetActualService.IncomeAccountFilter : BudgetActualService.ExpenseAccountFilter;
            string dimensions = income
                ? @"CAST(N'' AS NVARCHAR(50)) CostCenterCode, CAST(N'' AS NVARCHAR(200)) CostCenterName, CAST(N'' AS NVARCHAR(50)) ProjectCode,
  CAST(N'' AS NVARCHAR(50)) AccountBudgetGroup, CAST(N'' AS NVARCHAR(50)) ReportCardCode, CAST(N'' AS NVARCHAR(200)) ReportCardName"
                : @"ISNULL(cc.CostCenterCode, N'') CostCenterCode, ISNULL(cc.CostCenterName, N'') CostCenterName,
  ISNULL(p.ProjectCode, N'') ProjectCode, ISNULL(ag.BudgetGroupCode, N'') AccountBudgetGroup,
  ISNULL(rc.BudgetGroupCode, N'') ReportCardCode, ISNULL(rc.BudgetGroupName, N'') ReportCardName";
            string joins = income
                ? @"LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(gi.ProjectId, 0)
LEFT JOIN Erp_BudgetMainGroup mg WITH (NOLOCK) ON mg.RecId = a.BudgetGroupId AND ISNULL(mg.IsDeleted, 0) = 0"
                : @"LEFT JOIN Erp_CostCenter cc WITH (NOLOCK) ON cc.RecId = NULLIF(gi.CostCenterId, 0)
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(gi.ProjectId, 0)
LEFT JOIN Erp_BudgetMainGroup mg WITH (NOLOCK) ON mg.RecId = COALESCE(NULLIF(cc.BudgetGroupId, 0), NULLIF(a.BudgetGroupId, 0)) AND ISNULL(mg.IsDeleted, 0) = 0
LEFT JOIN Erp_BudgetMainGroup ag WITH (NOLOCK) ON ag.RecId = NULLIF(a.BudgetGroupId, 0) AND ISNULL(ag.IsDeleted, 0) = 0
LEFT JOIN Erp_BudgetMainGroup rc WITH (NOLOCK) ON rc.RecId = cc.BudgetReportId AND ISNULL(rc.IsDeleted, 0) = 0";
            string group = income
                ? "MONTH(gi.ReceiptDate), ISNULL(a.AccountCode, N''), ISNULL(a.AccountName, N''), ISNULL(mg.BudgetGroupCode, N''), ISNULL(mg.BudgetGroupName, N'')"
                : @"MONTH(gi.ReceiptDate), ISNULL(a.AccountCode, N''), ISNULL(a.AccountName, N''),
  ISNULL(cc.CostCenterCode, N''), ISNULL(cc.CostCenterName, N''), ISNULL(p.ProjectCode, N''),
  CASE WHEN REPLACE(REPLACE(ISNULL(ag.BudgetGroupCode, N''), N'Ç', N'C'), N'ç', N'c') IN (N'GC33', N'GC34')
       THEN ISNULL(ag.BudgetGroupCode, N'') ELSE ISNULL(mg.BudgetGroupCode, N'') END,
  CASE WHEN REPLACE(REPLACE(ISNULL(ag.BudgetGroupCode, N''), N'Ç', N'C'), N'ç', N'c') IN (N'GC33', N'GC34')
       THEN ISNULL(ag.BudgetGroupName, N'') ELSE ISNULL(mg.BudgetGroupName, N'') END,
  ISNULL(ag.BudgetGroupCode, N''),
  ISNULL(rc.BudgetGroupCode, N''), ISNULL(rc.BudgetGroupName, N'')";
            string groupCode = income
                ? "ISNULL(mg.BudgetGroupCode, N'') GroupCode, ISNULL(mg.BudgetGroupName, N'') GroupName,"
                : @"CASE WHEN REPLACE(REPLACE(ISNULL(ag.BudgetGroupCode, N''), N'Ç', N'C'), N'ç', N'c') IN (N'GC33', N'GC34')
       THEN ISNULL(ag.BudgetGroupCode, N'') ELSE ISNULL(mg.BudgetGroupCode, N'') END GroupCode,
  CASE WHEN REPLACE(REPLACE(ISNULL(ag.BudgetGroupCode, N''), N'Ç', N'C'), N'ç', N'c') IN (N'GC33', N'GC34')
       THEN ISNULL(ag.BudgetGroupName, N'') ELSE ISNULL(mg.BudgetGroupName, N'') END GroupName,";
            DataTable table = BudgetDb.Query(income ? "IncomeLive" : "ExpenseLive", @"
SELECT MONTH(gi.ReceiptDate) Mon, " + amount + @" Amt,
  ISNULL(a.AccountCode, N'') AccountCode, ISNULL(a.AccountName, N'') AccountName,
  " + groupCode + @"
  " + dimensions + @"
FROM " + BudgetSql.ActualLines("C", "Y") + @" gi
INNER JOIN " + BudgetSql.HeaderLines("C", "Y") + @" g ON g.RecId = gi.GLReceiptId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = gi.AccountId
" + joins + @"
WHERE g.CompanyId = @C
  AND ISNULL(p.ProjectCode, N'') <> N'" + BudgetManagementConsts.CanteenProjectCode + @"'
  AND gi.ReceiptDate >= DATEFROMPARTS(@Y, 1, 1) AND gi.ReceiptDate < DATEFROMPARTS(@Y + 1, 1, 1)"
                + BudgetActualService.ReceiptFilter + accountFilter + @"
GROUP BY " + group, yearArgs);
            foreach (DataRow row in table.Rows)
            {
                string code = BudgetDb.Str(row["AccountCode"]);
                if (income)
                {
                    byte? side = ResolveAccountSide(code);
                    if (side == null)
                        continue;
                    bundle.Income.Add(new FactRow
                    {
                        BudgetType = BudgetManagementConsts.GLAccountBudgetType,
                        CdType = BudgetManagementConsts.CDTypeIncome,
                        Measure = BudgetReportMeasures.Amount,
                        Month = BudgetDb.Int(row["Mon"]),
                        Value = BudgetDb.Dec(row["Amt"]),
                        AccountCode = code,
                        AccountDigits = BudgetCdTypeRules.Digits(code),
                        AccountName = BudgetDb.Str(row["AccountName"]),
                        AccountGroupCode = BudgetDb.Str(row["GroupCode"]),
                        AccountGroupName = BudgetDb.Str(row["GroupName"]),
                        AccountSide = side
                    });
                    continue;
                }
                bundle.Expense.Add(new FactRow
                {
                    BudgetType = BudgetManagementConsts.GLAccountBudgetType,
                    CdType = BudgetManagementConsts.CDTypeExpense,
                    Measure = BudgetReportMeasures.Amount,
                    Month = BudgetDb.Int(row["Mon"]),
                    Value = BudgetDb.Dec(row["Amt"]),
                    AccountCode = code,
                    AccountDigits = BudgetCdTypeRules.Digits(code),
                    AccountName = BudgetDb.Str(row["AccountName"]),
                    CostCenterCode = BudgetDb.Str(row["CostCenterCode"]),
                    CostCenterName = BudgetDb.Str(row["CostCenterName"]),
                    ProjectCode = BudgetDb.Str(row["ProjectCode"]),
                    MainGroupCode = BudgetDb.Str(row["GroupCode"]),
                    MainGroupName = BudgetDb.Str(row["GroupName"]),
                    AccountBudgetGroup = BudgetDb.Str(row["AccountBudgetGroup"]),
                    CostReportCardCode = BudgetDb.Str(row["ReportCardCode"]),
                    CostReportCardName = BudgetDb.Str(row["ReportCardName"])
                });
            }
        }

        static void LoadLiveForex(FactBundle bundle, Dictionary<string, object> yearArgs)
        {
            DataTable forex = BudgetDb.Query("ForexLive", @"
SELECT MONTH(r.RateDate) Mon, AVG(CAST(r.Price AS DECIMAL(28, 8))) Rate, ISNULL(f.ForexCode, N'') ForexCode
FROM " + BudgetSql.ForexRates + @" r
INNER JOIN Meta_Forex f WITH (NOLOCK) ON f.RecId = r.ForexId AND ISNULL(f.IsDeleted, 0) = 0 AND ISNULL(f.InUse, 0) = 1
WHERE r.RateDate >= DATEFROMPARTS(@Y, 1, 1) AND r.RateDate < DATEFROMPARTS(@Y + 1, 1, 1) AND ISNULL(r.Price, 0) <> 0
GROUP BY MONTH(r.RateDate), ISNULL(f.ForexCode, N'')", yearArgs);
            foreach (DataRow row in forex.Rows)
            {
                bundle.Forex.Add(new FactRow
                {
                    BudgetType = BudgetManagementConsts.ForexBudgetType,
                    Measure = BudgetReportMeasures.ForexRate,
                    Month = BudgetDb.Int(row["Mon"]),
                    Value = decimal.Round(BudgetDb.Dec(row["Rate"]), 8, MidpointRounding.AwayFromZero),
                    ForexCode = BudgetDb.Str(row["ForexCode"])
                });
            }
        }

        static byte? ResolveAccountSide(string accountCode)
        {
            string digits = BudgetCdTypeRules.Digits(accountCode);
            if (digits.Length < 2 || digits[0] != '6')
                return null;
            string two = digits.Substring(0, 2);
            if (CreditChars.Contains(two))
                return BudgetReportAccountSides.Credit;
            if (DebitChars.Contains(two))
                return BudgetReportAccountSides.Debit;
            return null;
        }
    }
}
