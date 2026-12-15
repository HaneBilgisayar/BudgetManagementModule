using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services.Workbook
{
    /// <summary>
    /// Karşılaştırma sonuçları. Saklanmış koşu yerine Live'daki bütçe ve fiili verisinden anlık liste üretilir; yeni tablo kullanılmaz.
    /// Tip 1: hizmet ve miktar (fatura envanter satırları). Tip 2: hesap, proje, masraf yeri ve tutar. Tip 5: hesap, departman ve kişi. Tip 10: döviz ve kur.
    /// Sıra: ay, hesap, hizmet, departman, döviz, proje, masraf yeri. Fark = fiili − bütçe. Dip toplam görünen satırların tutarıdır.
    /// </summary>
    public sealed class ComparePage : IWorkbookPage
    {
        public string Key => "budgetresult";

        public string Title => WorkbookMath.T("Karşılaştırma Sonuçları");

        public WorkbookSpan DefaultSpan => WorkbookSpan.Yearly;

        public WorkbookFeatures Features => WorkbookFeatures.CompareType | WorkbookFeatures.RowFilters;

        public WorkbookTheme Theme => WorkbookTheme.Compare;

        sealed class Line
        {
            public int Month;
            public string Account = string.Empty;
            public string Service = string.Empty;
            public string Department = string.Empty;
            public string Forex = string.Empty;
            public string Project = string.Empty;
            public string CostCenter = string.Empty;
            public decimal Budget;
            public decimal Actual;
            public decimal BudgetAmount;
            public decimal ActualAmount;
        }

        public WorkbookResult Build(WorkbookContext context)
        {
            WorkbookState state = context.State;
            bool[] use = state.UsedMonths;
            int type = state.CompareType;

            WorkbookTable t = new WorkbookTable(this, Title);
            t.Result.ExcelName = WorkbookMath.T("Karsilastirma sonuclari") + ".xlsx";
            t.Text("Month", "Ay", 90, false);
            string format;
            string measure;
            switch (type)
            {
                case 1:
                    t.Text("Service", "Hizmet", 240, false);
                    format = WorkbookFormats.Ton;
                    measure = "Miktar";
                    break;
                case 5:
                    t.Text("Account", "Hesap", 240, false);
                    t.Text("Department", "Departman", 200, false);
                    t.Text("Project", "Proje", 180, false);
                    format = WorkbookFormats.Qty;
                    measure = "Kişi";
                    break;
                case 10:
                    t.Text("Forex", "Döviz", 160, false);
                    format = WorkbookFormats.Rate4;
                    measure = "Kur";
                    break;
                default:
                    t.Text("Account", "Hesap", 240, false);
                    t.Text("Project", "Proje", 200, false);
                    t.Text("CostCenter", "Masraf Yeri", 200, false);
                    format = WorkbookFormats.Money2;
                    measure = "Tutar";
                    break;
            }
            string caption = WorkbookMath.T(measure);
            t.Number("B", WorkbookMath.T("Bütçe") + " " + caption, format, 130);
            t.Number("A", WorkbookMath.T("Fiili") + " " + caption, format, 130).IsActual = true;
            if (type != 5)
                t.Number("D", WorkbookMath.T("Fark") + " " + caption, format, 130);

            bool[] show = state.Span == WorkbookSpan.Seasonal ? state.Months : WorkbookMath.AllMonths();
            List<Line> windowLines = Lines(context, type)
                .Where(l => l.Month < 1 || l.Month > 12 || use[l.Month])
                .Where(l => state.Keep(l.Budget, l.Actual))
                .ToList();
            List<Line> lines = windowLines
                .Where(l => l.Month < 1 || l.Month > 12 || show[l.Month])
                .OrderBy(l => l.Month)
                .ThenBy(l => l.Account, StringComparer.OrdinalIgnoreCase)
                .ThenBy(l => l.Service, StringComparer.OrdinalIgnoreCase)
                .ThenBy(l => l.Department, StringComparer.OrdinalIgnoreCase)
                .ThenBy(l => l.Forex, StringComparer.OrdinalIgnoreCase)
                .ThenBy(l => l.Project, StringComparer.OrdinalIgnoreCase)
                .ThenBy(l => l.CostCenter, StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (Line line in lines)
            {
                DataRow row = t.Add(WorkbookKinds.Detail, format);
                row["Month"] = line.Month >= 1 && line.Month <= 12 ? WorkbookMath.MonthName(line.Month) : line.Month.ToString(CultureInfo.InvariantCulture);
                if (t.Table.Columns.Contains("Service"))
                    row["Service"] = line.Service;
                if (t.Table.Columns.Contains("Account"))
                    row["Account"] = line.Account;
                if (t.Table.Columns.Contains("Department"))
                    row["Department"] = line.Department;
                if (t.Table.Columns.Contains("Forex"))
                    row["Forex"] = line.Forex;
                if (t.Table.Columns.Contains("Project"))
                    row["Project"] = line.Project;
                if (t.Table.Columns.Contains("CostCenter"))
                    row["CostCenter"] = line.CostCenter;
                row["B"] = line.Budget;
                row["A"] = line.Actual;
                if (type != 5)
                    row["D"] = line.Actual - line.Budget;
            }

            if ((type == 1 || type == 2) && lines.Count > 0)
                t.Result.Footer.Add(new WorkbookFooterLine
                {
                    Label = WorkbookMath.T("Toplam tutar"),
                    Budget = windowLines.Sum(l => l.BudgetAmount),
                    Actual = windowLines.Sum(l => l.ActualAmount),
                    Back = "#DBEAFE",
                    IsBold = true
                });
            return t.Result;
        }

        static List<Line> Lines(WorkbookContext context, int type)
        {
            switch (type)
            {
                case 1:
                    return context.Cached("compare.1", () => Services(context));
                case 5:
                    return context.Cached("compare.5", () => Persons(context));
                case 10:
                    return context.Cached("compare.10", () => Forex(context));
                default:
                    return GLLines(context);
            }
        }

        static List<Line> GLLines(WorkbookContext context)
        {
            return BudgetLineSource.Expense(context).Concat(BudgetLineSource.Income(context))
                .Select(l => new Line
                {
                    Month = l.Month,
                    Account = l.AccountDisplay,
                    Project = l.ProjectDisplay,
                    CostCenter = l.CostCenterDisplay,
                    Budget = l.Budget,
                    Actual = l.Actual,
                    BudgetAmount = l.Budget,
                    ActualAmount = l.Actual
                }).ToList();
        }

        static List<Line> Services(WorkbookContext context)
        {
            const string sql = @"
;WITH Bud AS (
  SELECT MONTH(i.StartDate) AS Mon, i.ServiceCardId, SUM(ISNULL(i.Quantity, 0)) AS Qty, SUM(ISNULL(i.Amount, 0)) AS Amount
  FROM Erp_BudgetItem i WITH (NOLOCK)
  INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
  WHERE b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType AND ISNULL(i.ServiceCardId, 0) <> 0 AND ISNULL(i.IsApproved, 0) = 1
    AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(b.IsCancelled, 0) = 0
    AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0
    AND i.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND i.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)
  GROUP BY MONTH(i.StartDate), i.ServiceCardId
), Act AS (
  SELECT i.FiscalMonth AS Mon, i.ServiceCardId, SUM(ISNULL(i.Quantity, 0)) AS Qty, SUM(ISNULL(i.Amount, 0)) AS Amount
  FROM Erp_BudgetActualItem i WITH (NOLOCK)
  INNER JOIN Erp_BudgetActual a WITH (NOLOCK) ON a.RecId = i.BudgetActualId
  WHERE a.CompanyId = @CompanyId AND a.FiscalYear = @Year AND i.ItemType = " + BudgetManagementConsts.ActualItemTonnage + @" AND ISNULL(i.ServiceCardId, 0) <> 0
    AND ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1 AND ISNULL(i.IsDeleted, 0) = 0
  GROUP BY i.FiscalMonth, i.ServiceCardId
)
SELECT COALESCE(b.Mon, a.Mon) AS Mon, ISNULL(s.ServiceCode, N'') AS Code, ISNULL(s.ServiceName, N'') AS Name,
       ISNULL(b.Qty, 0) AS BudQty, ISNULL(a.Qty, 0) AS ActQty, ISNULL(b.Amount, 0) AS BudAmt, ISNULL(a.Amount, 0) AS ActAmt
FROM Bud b
FULL OUTER JOIN Act a ON a.Mon = b.Mon AND a.ServiceCardId = b.ServiceCardId
LEFT JOIN Erp_Service s WITH (NOLOCK) ON s.RecId = COALESCE(b.ServiceCardId, a.ServiceCardId)";
            DataTable table = BudgetDb.Query("CompareServices", sql, BudgetDb.Args(
                "CompanyId", context.CompanyId, "Year", context.Year, "BudgetType", BudgetManagementConsts.SalesBudgetType,
                "ReceiptType", (int)BudgetSettings.InvoiceTonnageReceiptType));
            return table.Rows.Cast<DataRow>().Select(r => new Line
            {
                Month = BudgetDb.Int(r["Mon"]),
                Service = WorkbookMath.Display(BudgetDb.Str(r["Code"]), BudgetDb.Str(r["Name"])),
                Budget = BudgetDb.Dec(r["BudQty"]),
                Actual = BudgetDb.Dec(r["ActQty"]),
                BudgetAmount = BudgetDb.Dec(r["BudAmt"]),
                ActualAmount = BudgetDb.Dec(r["ActAmt"])
            }).ToList();
        }

        static List<Line> Persons(WorkbookContext context)
        {
            string sql = @"
SELECT MONTH(i.StartDate) AS Mon, ISNULL(a.AccountCode, N'') AS AccountCode, ISNULL(a.AccountName, N'') AS AccountName,
       ISNULL(d.DepartmentCode, N'') AS DepartmentCode, ISNULL(d.DepartmentName, N'') AS DepartmentName,
       ISNULL(p.ProjectCode, N'') AS ProjectCode, ISNULL(p.ProjectName, N'') AS ProjectName,
       MAX(CAST(ISNULL(i.Pax, 0) AS DECIMAL(28,4))) AS Pax, MAX(CAST(ISNULL(ap.Pax, 0) AS DECIMAL(28,4))) AS ActualPax
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.ItemId, 0), i.AccountId)
LEFT JOIN Erp_Department d WITH (NOLOCK) ON d.RecId = NULLIF(i.DepartmentId, 0)
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
LEFT JOIN (
    SELECT ai.ProjectId, ai.FiscalMonth, MAX(ISNULL(ai.Pax, 0)) AS Pax
    FROM Erp_BudgetActualItem ai WITH (NOLOCK)
    INNER JOIN Erp_BudgetActual ah WITH (NOLOCK) ON ah.RecId = ai.BudgetActualId
    WHERE ah.CompanyId = @CompanyId AND ah.FiscalYear = @Year
      AND ISNULL(ah.IsDeleted, 0) = 0 AND ISNULL(ah.IsApproved, 0) = 1
      AND ISNULL(ai.IsDeleted, 0) = 0 AND ai.ItemType = " + BudgetManagementConsts.ActualItemPersonnel + @"
    GROUP BY ai.ProjectId, ai.FiscalMonth
) ap ON ap.ProjectId = ISNULL(i.ProjectId, 0) AND ap.FiscalMonth = MONTH(i.StartDate)
WHERE b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType AND ISNULL(i.AccountId, 0) > 0" + BudgetWriter.ActiveBudgetFilter + BudgetSettings.PersonnelLikeSql("a", true) + @"
  AND i.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND i.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)
GROUP BY MONTH(i.StartDate), a.AccountCode, a.AccountName, d.DepartmentCode, d.DepartmentName, p.ProjectCode, p.ProjectName";
            DataTable table = BudgetDb.Query("ComparePersons", sql, BudgetDb.Args("CompanyId", context.CompanyId, "Year", context.Year, "BudgetType", BudgetManagementConsts.PersonnelBudgetType));
            return table.Rows.Cast<DataRow>().Select(r => new Line
            {
                Month = BudgetDb.Int(r["Mon"]),
                Account = WorkbookMath.Display(BudgetDb.Str(r["AccountCode"]), BudgetDb.Str(r["AccountName"])),
                Department = WorkbookMath.Display(BudgetDb.Str(r["DepartmentCode"]), BudgetDb.Str(r["DepartmentName"])),
                Project = WorkbookMath.Display(BudgetDb.Str(r["ProjectCode"]), BudgetDb.Str(r["ProjectName"])),
                Budget = BudgetDb.Dec(r["Pax"]),
                Actual = BudgetDb.Dec(r["ActualPax"])
            }).ToList();
        }

        static List<Line> Forex(WorkbookContext context)
        {
            Dictionary<int, decimal[]> budget = ForexBudgetService.Read(context.Year);
            Dictionary<int, decimal[]> actual = BudgetActualService.ForexAverages(context.Year);
            Dictionary<int, string> names = BudgetDb.Query("CompareForex", "SELECT RecId, ISNULL(ForexCode, N'') AS Code, ISNULL(ForexName, N'') AS Name FROM Meta_Forex WITH (NOLOCK)")
                .Rows.Cast<DataRow>()
                .ToDictionary(r => BudgetDb.Int(r["RecId"]), r => WorkbookMath.Display(BudgetDb.Str(r["Code"]), BudgetDb.Str(r["Name"])));
            List<Line> lines = new List<Line>();
            foreach (int forexId in budget.Keys.Union(actual.Keys))
            {
                budget.TryGetValue(forexId, out decimal[] b);
                actual.TryGetValue(forexId, out decimal[] a);
                for (int m = 1; m <= 12; m++)
                {
                    decimal bv = b?[m] ?? 0m;
                    decimal av = a?[m] ?? 0m;
                    if (bv == 0m && av == 0m)
                        continue;
                    lines.Add(new Line
                    {
                        Month = m,
                        Forex = names.TryGetValue(forexId, out string name) ? name : forexId.ToString(CultureInfo.InvariantCulture),
                        Budget = bv,
                        Actual = av
                    });
                }
            }
            return lines;
        }
    }
}
