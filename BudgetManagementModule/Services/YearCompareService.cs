using System;
using System.Collections.Generic;
using System.Data;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>İki yılı yan yana okur. Fark, seçilen yıl eksi karşılaştırma yılıdır. Fiş yazmaz.</summary>
    public static class YearCompareService
    {
        public const int ExpensePlace = 10;
        public const int CustomerTonnage = 11;
        public const int CompareResult = 12;
        public const int Workbook = 13;
        public const int Cover = 14;
        public const int CostCenter = 15;
        public const int Project = 16;
        public const int ExpenseAccount = 17;
        public const int Income = 18;
        public const int SalesTonnage = 19;
        public const int MainGroup = 20;
        public const int BudgetGroup = 21;
        public const int CoverReport = 22;

        public static string Load(int companyId, int year, int kind, out DataTable grid)
        {
            return Load(companyId, year, year - 1, kind, "Fiili", out grid);
        }

        public static string Load(int companyId, int year, int compareYear, int kind, out DataTable grid)
        {
            return Load(companyId, year, compareYear, kind, "Fiili", out grid);
        }

        public static string Load(int companyId, int year, int compareYear, int kind, string valueMode, out DataTable grid)
        {
            grid = CompareTable();
            if (companyId <= 0 || year <= 0)
                return "Yıl seçili değil.";
            if (compareYear <= 0)
                compareYear = year - 1;
            if (kind == Workbook)
                return DefinedReport(companyId, year, compareYear, BudgetReportCodes.Genel, valueMode, grid);
            if (kind == Cover)
                return DefinedReport(companyId, year, compareYear, BudgetReportCodes.Kapak, valueMode, grid);
            if (kind == CustomerTonnage || kind == SalesTonnage || kind == Income)
                return LoadTonnage(companyId, year, compareYear, kind, valueMode, grid);
            if (kind == CoverReport)
                return CoverFieldCompare(companyId, year, compareYear, grid);
            if (kind == CompareResult)
                return CoverCompare(companyId, year, compareYear, grid);
            if (IsVariance(kind))
                return LoadVariance(companyId, year, compareYear, kind, valueMode, grid);
            return "Rapor türü yok.";
        }

        static string DefinedReport(int companyId, int year, int compareYear, string code, string valueMode, DataTable grid)
        {
            bool paired = valueMode == "Bütçe Fiili";
            bool budget = paired || valueMode == "Bütçe";
            bool actual = !string.Equals(valueMode, "Bütçe", StringComparison.Ordinal);
            if (budget)
            {
                PutReport(grid, RunDefined(companyId, year, code, actual), true, false, paired);
                PutReport(grid, RunDefined(companyId, compareYear, code, actual), false, false, paired);
            }
            if (actual)
            {
                PutReport(grid, RunDefined(companyId, year, code, true), true, true, paired);
                PutReport(grid, RunDefined(companyId, compareYear, code, true), false, true, paired);
            }
            if (paired)
                StampYear(grid);
            Finish(grid);
            return null;
        }

        static BudgetReportRunResult RunDefined(int companyId, int year, string code, bool actual)
        {
            return BudgetReportEngine.Run(new BudgetReportRunOptions
            {
                CompanyId = companyId,
                Year = year,
                ReportCode = code,
                IncludeActual = actual
            });
        }

        static string CoverCompare(int companyId, int year, int compareYear, DataTable grid)
        {
            WriteCover(grid, companyId, year, true);
            WriteCover(grid, companyId, compareYear, false);
            Finish(grid);
            return null;
        }

        /// <summary>Kapak Raporu satırları. Seçilen yıl ve karşılaştırma yılı bütçe ile fiiliyi taşır.</summary>
        static string CoverFieldCompare(int companyId, int year, int compareYear, DataTable grid)
        {
            string error = WriteCoverField(grid, companyId, year, true);
            if (error != null)
                return error;
            error = WriteCoverField(grid, companyId, compareYear, false);
            if (error != null)
                return error;
            Finish(grid);
            return null;
        }

        static string WriteCoverField(DataTable grid, int companyId, int year, bool current)
        {
            BudgetReportRunResult result = CoverFieldReport.Run(companyId, year, true);
            if (result == null)
                return "Kapak raporu okunamadı.";
            if (!string.IsNullOrEmpty(result.Error))
                return result.Error;
            foreach (BudgetReportResultRow row in result.Rows)
            {
                if (row == null)
                    continue;
                string code = CoverFieldCode(row);
                string label = row.Label ?? "";
                bool any = false;
                for (int month = 1; month <= 12; month++)
                {
                    decimal budget = row.Months[month];
                    decimal actual = row.ActualMonths[month];
                    if (budget == 0m && actual == 0m)
                        continue;
                    any = true;
                    DataRow target = Touch(grid, month, code, label, "");
                    CopyYear(grid, target, code, "");
                    if (current)
                    {
                        target["BudgetThis"] = BudgetDb.Dec(target["BudgetThis"]) + budget;
                        target["ActualThis"] = BudgetDb.Dec(target["ActualThis"]) + actual;
                    }
                    else
                    {
                        target["BudgetPrior"] = BudgetDb.Dec(target["BudgetPrior"]) + budget;
                        target["ActualPrior"] = BudgetDb.Dec(target["ActualPrior"]) + actual;
                    }
                }
                if (!any)
                {
                    DataRow holder = Touch(grid, 0, code, label, "");
                    CopyYear(grid, holder, code, "");
                }
                if (current)
                {
                    Stamp(grid, code, "", "YearBudget", row.YearValue);
                    Stamp(grid, code, "", "YearActual", row.ActualYear);
                }
                else
                {
                    Stamp(grid, code, "", "YearBudgetPrior", row.YearValue);
                    Stamp(grid, code, "", "YearPrior", row.ActualYear);
                }
                string display = string.IsNullOrWhiteSpace(row.LineCode) ? "" : (row.MainGroupCode ?? row.LineCode);
                PaintCover(grid, code, row.Sira, display, label, row.Tone, current);
                StampText(grid, code, "LineKind", row.LineKind ?? "");
            }
            return null;
        }

        static string CoverFieldCode(BudgetReportResultRow row)
        {
            string code = (row.LineCode ?? "").Trim();
            if (code.Length > 0)
                return code;
            return "HDR:" + row.Sira.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        static void StampText(DataTable grid, string code, string column, string value)
        {
            if (!grid.Columns.Contains(column) || string.IsNullOrEmpty(value))
                return;
            foreach (DataRow row in grid.Rows)
            {
                if (SameLine(row, code, ""))
                    row[column] = value;
            }
        }

        static void WriteCover(DataTable grid, int companyId, int year, bool current)
        {
            foreach (BudgetReportResultRow row in BudgetDetailEngine.CoverCompareRows(companyId, year, true))
            {
                bool any = false;
                for (int month = 1; month <= 12; month++)
                {
                    decimal budget = row.Months[month];
                    decimal actual = row.ActualMonths[month];
                    if (budget == 0m && actual == 0m)
                        continue;
                    any = true;
                    DataRow target = Touch(grid, month, row.LineCode, row.Label, "");
                    CopyYear(grid, target, row.LineCode, "");
                    if (current)
                    {
                        target["BudgetThis"] = BudgetDb.Dec(target["BudgetThis"]) + budget;
                        target["ActualThis"] = BudgetDb.Dec(target["ActualThis"]) + actual;
                    }
                    else
                    {
                        target["BudgetPrior"] = BudgetDb.Dec(target["BudgetPrior"]) + budget;
                        target["ActualPrior"] = BudgetDb.Dec(target["ActualPrior"]) + actual;
                    }
                }
                if (!any)
                {
                    DataRow holder = Touch(grid, 0, row.LineCode, row.Label, "");
                    CopyYear(grid, holder, row.LineCode, "");
                }
                if (current)
                {
                    Stamp(grid, row.LineCode, "", "YearBudget", row.YearValue);
                    Stamp(grid, row.LineCode, "", "YearActual", row.ActualYear);
                }
                else
                {
                    Stamp(grid, row.LineCode, "", "YearBudgetPrior", row.YearValue);
                    Stamp(grid, row.LineCode, "", "YearPrior", row.ActualYear);
                }
                PaintCover(grid, row.LineCode, row.Sira, row.MainGroupCode, row.Label, row.Tone, current);
            }
        }

        static void PaintCover(DataTable grid, string code, int sira, string display, string name, string tone, bool current)
        {
            foreach (DataRow row in grid.Rows)
            {
                if (!SameLine(row, code, ""))
                    continue;
                if (current || BudgetDb.Int(row["Sira"]) == 0)
                    row["Sira"] = sira;
                if (current || BudgetDb.Str(row["DisplayCode"]).Length == 0)
                    row["DisplayCode"] = display ?? "";
                if (!string.IsNullOrEmpty(name) && (current || BudgetDb.Str(row["Name"]).Length == 0))
                    row["Name"] = name;
                if (current || BudgetDb.Str(row["Tone"]).Length == 0)
                    row["Tone"] = tone ?? "";
            }
        }

        static string DetailCompare(int companyId, int year, int compareYear, DataTable grid)
        {
            WriteSeries(grid, companyId, year, true);
            WriteSeries(grid, companyId, compareYear, false);
            Finish(grid);
            return null;
        }

        static void WriteSeries(DataTable grid, int companyId, int year, bool current)
        {
            BudgetReportRunResult result = new BudgetReportRunResult();
            result.Rows.AddRange(BudgetDetailEngine.ReportRows(companyId, year, true, null));
            foreach (BudgetReportResultRow row in result.Rows)
            {
                if (!string.IsNullOrEmpty(row.MainGroupCode))
                    row.LineCode = row.MainGroupCode;
                if (!BudgetReportEngine.ShowsOnGrid(row, true))
                    continue;
                string detail = row.Account ?? row.CostCenter ?? string.Empty;
                bool any = false;
                for (int month = 1; month <= 12; month++)
                {
                    decimal budget = row.Months[month];
                    decimal actual = row.ActualMonths[month];
                    if (budget == 0m && actual == 0m)
                        continue;
                    any = true;
                    DataRow target = Touch(grid, month, row.LineCode, row.Label, detail);
                    CopyYear(grid, target, row.LineCode, detail);
                    if (current)
                    {
                        target["BudgetThis"] = BudgetDb.Dec(target["BudgetThis"]) + budget;
                        target["ActualThis"] = BudgetDb.Dec(target["ActualThis"]) + actual;
                    }
                    else
                    {
                        target["BudgetPrior"] = BudgetDb.Dec(target["BudgetPrior"]) + budget;
                        target["ActualPrior"] = BudgetDb.Dec(target["ActualPrior"]) + actual;
                    }
                }
                bool yearHas = row.YearValue != 0m || row.ActualYear != 0m;
                if (!any && yearHas)
                {
                    DataRow holder = Touch(grid, 0, row.LineCode, row.Label, detail);
                    CopyYear(grid, holder, row.LineCode, detail);
                }
                if (!any && !yearHas)
                    continue;
                if (current)
                {
                    Stamp(grid, row.LineCode, detail, "YearBudget", row.YearValue);
                    Stamp(grid, row.LineCode, detail, "YearActual", row.ActualYear);
                }
                else
                {
                    Stamp(grid, row.LineCode, detail, "YearBudgetPrior", row.YearValue);
                    Stamp(grid, row.LineCode, detail, "YearPrior", row.ActualYear);
                }
            }
        }

        static void CopyYear(DataTable grid, DataRow target, string code, string detail)
        {
            foreach (DataRow row in grid.Rows)
            {
                if (row == target || !SameLine(row, code, detail))
                    continue;
                target["YearBudget"] = row["YearBudget"];
                target["YearActual"] = row["YearActual"];
                target["YearBudgetPrior"] = row["YearBudgetPrior"];
                target["YearPrior"] = row["YearPrior"];
                return;
            }
        }

        static void Stamp(DataTable grid, string code, string detail, string column, decimal value)
        {
            foreach (DataRow row in grid.Rows)
            {
                if (SameLine(row, code, detail))
                    row[column] = value;
            }
        }

        static bool SameLine(DataRow row, string code, string detail)
        {
            return string.Equals(BudgetDb.Str(row["Code"]), code, StringComparison.OrdinalIgnoreCase)
                && string.Equals(BudgetDb.Str(row["Detail"]), detail, StringComparison.OrdinalIgnoreCase);
        }

        static void PutReport(DataTable grid, BudgetReportRunResult result, bool current, bool actual, bool paired)
        {
            if (result == null || !string.IsNullOrEmpty(result.Error))
                return;
            foreach (BudgetReportResultRow row in result.Rows)
            {
                if (!BudgetReportEngine.ShowsOnGrid(row, true))
                    continue;
                for (int month = 1; month <= 12; month++)
                {
                    decimal value = actual ? row.ActualMonths[month] : row.Months[month];
                    if (value == 0m)
                        continue;
                    DataRow target = Touch(grid, month, row.LineCode, row.Label, row.Account ?? row.CostCenter ?? string.Empty);
                    string column = paired
                        ? (actual ? (current ? "ActualThis" : "ActualPrior") : (current ? "BudgetThis" : "BudgetPrior"))
                        : (current ? "ThisAmount" : "LastAmount");
                    target[column] = BudgetDb.Dec(target[column]) + value;
                }
            }
        }

        /// <summary>Satış tonaj cari miktarıdır. Satış gelir aynı cari satırında tutardır. Bütçe satış bütçesi, diğer seçimler fiili kümedir.</summary>
        static string LoadTonnage(int companyId, int year, int compareYear, int kind, string valueMode, DataTable grid)
        {
            bool amount = kind == Income;
            bool paired = valueMode == "Bütçe Fiili";
            bool budget = paired || valueMode == "Bütçe";
            bool actual = paired || !string.Equals(valueMode, "Bütçe", StringComparison.Ordinal);
            if (budget)
            {
                string sql = TonnageSql(kind == CustomerTonnage, false, amount);
                WriteTonnage(grid, sql, companyId, year, true, amount, paired, true);
                WriteTonnage(grid, sql, companyId, compareYear, false, amount, paired, true);
            }
            if (actual)
            {
                string sql = TonnageSql(kind == CustomerTonnage, true, amount);
                WriteTonnage(grid, sql, companyId, year, true, amount, paired, false);
                WriteTonnage(grid, sql, companyId, compareYear, false, amount, paired, false);
            }
            if (paired)
                StampYear(grid);
            Finish(grid);
            return null;
        }

        static void WriteTonnage(DataTable grid, string sql, int companyId, int year, bool current, bool amount, bool paired, bool budgetSide)
        {
            DataTable source = BudgetDb.Query("YcTonnage", sql, BudgetDb.Args("C", companyId, "Y", year));
            string column;
            if (paired)
                column = budgetSide
                    ? (current ? "BudgetThis" : "BudgetPrior")
                    : (current ? "ActualThis" : "ActualPrior");
            else
                column = amount
                    ? (current ? "ThisAmount" : "LastAmount")
                    : (current ? "ThisQuantity" : "LastQuantity");
            foreach (DataRow src in source.Rows)
            {
                decimal value = BudgetDb.Dec(src["Value"]);
                if (value == 0m)
                    continue;
                DataRow row = Touch(grid, BudgetDb.Int(src["Mon"]), BudgetDb.Str(src["Code"]), BudgetDb.Str(src["Name"]), BudgetDb.Str(src["Detail"]));
                row[column] = BudgetDb.Dec(row[column]) + value;
            }
        }

        static string TonnageSql(bool service, bool actual, bool amount)
        {
            string measure = (amount ? "SUM(ISNULL(i.Amount, 0))" : "SUM(ISNULL(i.Quantity, 0))") + " AS Value";
            string detail = service
                ? "LTRIM(RTRIM(ISNULL(s.ServiceCode, N'') + N' ' + ISNULL(s.ServiceName, N'')))"
                : "N''";
            string serviceJoin = service
                ? "LEFT JOIN Erp_Service s WITH (NOLOCK) ON s.RecId = COALESCE(NULLIF(i.ServiceCardId, 0), NULLIF(i.ItemId, 0))"
                : string.Empty;
            string serviceGroup = service ? ", ISNULL(s.ServiceCode, N''), ISNULL(s.ServiceName, N'')" : string.Empty;
            if (actual)
                return @"
SELECT i.FiscalMonth AS Mon, ISNULL(c.CurrentAccountCode, N'') AS Code, MAX(ISNULL(c.CurrentAccountName, N'')) AS Name, " + detail + @" AS Detail,
       " + measure + @"
FROM Erp_BudgetActualItem i WITH (NOLOCK)
INNER JOIN Erp_BudgetActual a WITH (NOLOCK) ON a.RecId = i.BudgetActualId
INNER JOIN Erp_CurrentAccount c WITH (NOLOCK) ON c.RecId = i.CurrentAccountId
" + serviceJoin + @"
WHERE a.CompanyId = @C AND a.FiscalYear = @Y AND i.ItemType = " + BudgetManagementConsts.ActualItemTonnage + @"
  AND ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1 AND ISNULL(i.IsDeleted, 0) = 0
GROUP BY i.FiscalMonth, ISNULL(c.CurrentAccountCode, N'')" + serviceGroup;
            return @"
SELECT MONTH(i.StartDate) AS Mon, ISNULL(c.CurrentAccountCode, N'') AS Code, ISNULL(c.CurrentAccountName, N'') AS Name, " + detail + @" AS Detail,
       " + measure + @"
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
LEFT JOIN Erp_CurrentAccount c WITH (NOLOCK) ON c.RecId = i.CurrentAccountId
" + serviceJoin + @"
WHERE b.CompanyId = @C AND b.BudgetType = " + BudgetManagementConsts.SalesBudgetType + @"
  AND ISNULL(i.CurrentAccountId, 0) <> 0
  AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter + @"
GROUP BY MONTH(i.StartDate), ISNULL(c.CurrentAccountCode, N''), ISNULL(c.CurrentAccountName, N'')" + serviceGroup;
        }

        static bool IsVariance(int kind)
        {
            return kind == ExpensePlace || kind == CostCenter || kind == BudgetGroup || kind == Project || kind == ExpenseAccount || kind == MainGroup;
        }

        /// <summary>
        /// Gider yeri, masraf yeri, bütçe grup ve proje fiilisi iki yılın muhasebe hareketinden okunur.
        /// Gider yerinde eşleşme proje, grup, hesap ve masraf kodudur. Masraf yerinde masraf kodu, bütçe grupta grup kodu, projede proje kodudur.
        /// Diğer kırılımlar tip 2, personel tipi ve tip 20 fiiliden gelir. Değer seçimine göre bütçe, fiili veya ikisi yazılır.
        /// </summary>
        static string LoadVariance(int companyId, int year, int compareYear, int kind, string valueMode, DataTable grid)
        {
            bool paired = valueMode == "Bütçe Fiili";
            bool budget = paired || valueMode == "Bütçe";
            string sql = VarianceSql(kind);
            WriteVariance(grid, sql, companyId, year, true, paired, budget);
            WriteVariance(grid, sql, companyId, compareYear, false, paired, budget);
            if (paired)
                StampYear(grid);
            Finish(grid);
            return null;
        }

        static void WriteVariance(DataTable grid, string sql, int companyId, int year, bool current, bool paired, bool budget)
        {
            DataTable source = BudgetDb.Query("YcVariance", sql, BudgetDb.Args("C", companyId, "Y", year));
            foreach (DataRow src in source.Rows)
            {
                int month = BudgetDb.Int(src["Mon"]);
                decimal bud = BudgetDb.Dec(src["Budget"]);
                decimal act = BudgetDb.Dec(src["Actual"]);
                if (month < 1 || month > 12)
                    continue;
                if (paired)
                {
                    if (bud == 0m && act == 0m)
                        continue;
                }
                else if ((budget ? bud : act) == 0m)
                    continue;
                DataRow line = Touch(grid, month, BudgetDb.Str(src["Code"]), BudgetDb.Str(src["Name"]), BudgetDb.Str(src["Detail"]));
                string title = BudgetDb.Str(src["Name"]);
                if (title.Length > 0 && (current || BudgetDb.Str(line["Name"]).Length == 0))
                    line["Name"] = title;
                CopySplit(line, src, current);
                if (paired)
                {
                    line[current ? "BudgetThis" : "BudgetPrior"] = BudgetDb.Dec(line[current ? "BudgetThis" : "BudgetPrior"]) + bud;
                    line[current ? "ActualThis" : "ActualPrior"] = BudgetDb.Dec(line[current ? "ActualThis" : "ActualPrior"]) + act;
                    continue;
                }
                string column = current ? "ThisAmount" : "LastAmount";
                line[column] = BudgetDb.Dec(line[column]) + (budget ? bud : act);
            }
        }

        static void CopySplit(DataRow row, DataRow src, bool overwrite)
        {
            foreach (string column in new[] { "GroupCode", "GroupName", "AccountCode", "AccountName", "ProjectCode", "ProjectName", "CostCode", "CostName" })
            {
                if (!src.Table.Columns.Contains(column) || !row.Table.Columns.Contains(column))
                    continue;
                string value = BudgetDb.Str(src[column]);
                if (value.Length == 0)
                    continue;
                if (!overwrite && BudgetDb.Str(row[column]).Length > 0)
                    continue;
                row[column] = value;
            }
        }

        static string VarianceSql(int kind)
        {
            bool income = kind == Income;
            bool place = kind == ExpensePlace;
            bool movement = place || kind == CostCenter || kind == BudgetGroup || kind == Project;
            int cd = income ? BudgetManagementConsts.CDTypeIncome : BudgetManagementConsts.CDTypeExpense;
            string accountFilter = income ? BudgetActualService.IncomeAccountFilter : BudgetActualService.ExpenseAccountFilter;
            string dims = income ? "0, 0" : "ISNULL(i.CostCenterId, 0), ISNULL(i.ProjectId, 0)";
            string personnelDims = place ? "0, ISNULL(i.ProjectId, 0)" : dims;
            string account = BudgetManagementConsts.BudgetAccountExpr;
            string code;
            string name;
            string detail;
            if (place)
            {
                code = "ISNULL(p.ProjectCode, N'')";
                name = "ISNULL(p.ProjectName, N'')";
                detail = "ISNULL(mg.BudgetGroupCode, N'') + N'|' + ISNULL(a.AccountCode, N'') + N'|' + ISNULL(cc.CostCenterCode, N'')";
            }
            else if (kind == CostCenter)
            {
                code = "ISNULL(cc.CostCenterCode, N'')";
                name = "ISNULL(cc.CostCenterName, N'')";
                detail = "N''";
            }
            else if (kind == BudgetGroup)
            {
                code = "ISNULL(mg.BudgetGroupCode, N'')";
                name = "ISNULL(mg.BudgetGroupName, N'')";
                detail = "N''";
            }
            else if (kind == Project)
            {
                code = "ISNULL(p.ProjectCode, N'')";
                name = "ISNULL(p.ProjectName, N'')";
                detail = "N''";
            }
            else if (kind == ExpenseAccount)
            {
                code = "ISNULL(a.AccountCode, N'')";
                name = "ISNULL(a.AccountName, N'')";
                detail = "ISNULL(mg.BudgetGroupCode, N'') + N' ' + ISNULL(mg.BudgetGroupName, N'') + N' / ' + ISNULL(p.ProjectCode, N'') + N' / ' + ISNULL(cc.CostCenterCode, N'')";
            }
            else if (income)
            {
                code = "ISNULL(a.AccountCode, N'')";
                name = "ISNULL(a.AccountName, N'')";
                detail = "N''";
            }
            else
            {
                code = "ISNULL(mg.BudgetGroupCode, N'')";
                name = "ISNULL(mg.BudgetGroupName, N'')";
                detail = "ISNULL(p.ProjectCode, N'') + N'|' + ISNULL(cc.CostCenterCode, N'') + N'|' + ISNULL(a.AccountCode, N'')";
            }
            string detailGroup = detail == "N''" ? string.Empty : detail + ", ";
            bool split = place || kind == ExpenseAccount || kind == MainGroup;
            string splitSelect = split
                ? @"ISNULL(mg.BudgetGroupCode, N'') AS GroupCode, ISNULL(mg.BudgetGroupName, N'') AS GroupName,
       ISNULL(a.AccountCode, N'') AS AccountCode, ISNULL(a.AccountName, N'') AS AccountName,
       ISNULL(p.ProjectCode, N'') AS ProjectCode, ISNULL(p.ProjectName, N'') AS ProjectName,
       ISNULL(cc.CostCenterCode, N'') AS CostCode, ISNULL(cc.CostCenterName, N'') AS CostName,"
                : string.Empty;
            string splitGroup = split
                ? @"ISNULL(mg.BudgetGroupCode, N''), ISNULL(mg.BudgetGroupName, N''),
         ISNULL(a.AccountCode, N''), ISNULL(a.AccountName, N''),
         ISNULL(p.ProjectCode, N''), ISNULL(p.ProjectName, N''),
         ISNULL(cc.CostCenterCode, N''), ISNULL(cc.CostCenterName, N''),"
                : string.Empty;
            string personnel = income ? string.Empty : @"
  UNION ALL
  SELECT COALESCE(NULLIF(i.ItemId, 0), i.AccountId), " + personnelDims + @", MONTH(i.StartDate), ISNULL(i.Amount, 0), CAST(0 AS DECIMAL(28,8))
  FROM Erp_BudgetItem i WITH (NOLOCK)
  INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
  INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.ItemId, 0), i.AccountId)
  WHERE b.CompanyId = @C AND b.BudgetType = " + BudgetManagementConsts.PersonnelBudgetType + @"
    AND ISNULL(i.AccountId, 0) > 0
    AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter + BudgetSettings.PersonnelLikeSql("a", true);
            string actual = movement
                ? PlaceMovementSql(accountFilter)
                : @"
  SELECT COALESCE(NULLIF(i.ItemId, 0), i.AccountId), " + dims + @", MONTH(i.StartDate), CAST(0 AS DECIMAL(28,8)), ISNULL(i.Amount, 0)
  FROM Erp_BudgetItem i WITH (NOLOCK)
  INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
  INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.ItemId, 0), i.AccountId)
  WHERE b.CompanyId = @C AND b.BudgetType = " + BudgetManagementConsts.ActualBudgetType + @"
    AND i.Pax IS NULL AND ISNULL(i.CDType, " + cd + ") = " + cd + @"
    AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter + accountFilter;
            return @"
;WITH Src (AccountId, CostCenterId, ProjectId, Mon, Bud, Act) AS (
  SELECT " + account + ", " + dims + @", MONTH(i.StartDate), ISNULL(i.Amount, 0), CAST(0 AS DECIMAL(28,8))
  FROM Erp_BudgetItem i WITH (NOLOCK)
  INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
  INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = " + account + @"
  WHERE b.CompanyId = @C AND b.BudgetType = " + BudgetManagementConsts.GLAccountBudgetType + @"
    AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
    AND i.Pax IS NULL AND ISNULL(i.CDType, " + cd + ") = " + cd + BudgetWriter.ActiveBudgetFilter + accountFilter + (income ? string.Empty : BudgetSettings.PersonnelLikeSql("a", false)) + personnel + @"
  UNION ALL
  " + actual + @"
)
SELECT " + code + " AS Code, " + name + " AS Name, " + detail + " AS Detail, " + splitSelect + @" s.Mon AS Mon,
       SUM(s.Bud) AS Budget, SUM(s.Act) AS Actual
FROM Src s
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = s.AccountId
LEFT JOIN Erp_CostCenter cc WITH (NOLOCK) ON cc.RecId = NULLIF(s.CostCenterId, 0)
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(s.ProjectId, 0)
LEFT JOIN Erp_BudgetMainGroup mg WITH (NOLOCK) ON mg.RecId = COALESCE(NULLIF(a.BudgetGroupId, 0), NULLIF(cc.BudgetGroupId, 0)) AND ISNULL(mg.IsDeleted, 0) = 0
GROUP BY " + code + ", " + name + ", " + detailGroup + splitGroup + " s.Mon";
        }

        /// <summary>Gider yeri, masraf yeri, bütçe grup ve proje fiilisi. İki yıl da onaylı muhasebe hareketinden, borç eksi alacak olarak okunur.</summary>
        static string PlaceMovementSql(string accountFilter)
        {
            return @"
  SELECT gi.AccountId, ISNULL(gi.CostCenterId, 0), ISNULL(gi.ProjectId, 0), MONTH(gi.ReceiptDate),
         CAST(0 AS DECIMAL(28,8)), ISNULL(gi.Debit, 0) - ISNULL(gi.Credit, 0)
  FROM " + BudgetSql.ActualLines("C", "Y") + @" gi
  INNER JOIN (
    SELECT a.RecId, a.CompanyId,
           CAST(1 AS tinyint) AS IsApproved, CAST(0 AS tinyint) AS IsDeleted, CAST(0 AS tinyint) AS IsCancelled
    FROM Erp_BudgetActual a WITH (NOLOCK)
    WHERE a.CompanyId = @C AND a.FiscalYear = @Y
      AND ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1
  ) g ON g.RecId = gi.GLReceiptId
  INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = gi.AccountId
  WHERE g.CompanyId = @C
    AND gi.ReceiptDate >= DATEFROMPARTS(@Y, 1, 1) AND gi.ReceiptDate < DATEFROMPARTS(@Y + 1, 1, 1)"
                + BudgetActualService.ReceiptFilter + accountFilter;
        }

        static void StampYear(DataTable grid)
        {
            var sums = new Dictionary<string, decimal[]>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in grid.Rows)
            {
                string key = BudgetDb.Str(row["Code"]) + "|" + BudgetDb.Str(row["Detail"]);
                decimal[] bag;
                if (!sums.TryGetValue(key, out bag))
                {
                    bag = new decimal[4];
                    sums[key] = bag;
                }
                bag[0] += BudgetDb.Dec(row["BudgetThis"]);
                bag[1] += BudgetDb.Dec(row["ActualThis"]);
                bag[2] += BudgetDb.Dec(row["BudgetPrior"]);
                bag[3] += BudgetDb.Dec(row["ActualPrior"]);
            }
            foreach (DataRow row in grid.Rows)
            {
                decimal[] bag = sums[BudgetDb.Str(row["Code"]) + "|" + BudgetDb.Str(row["Detail"])];
                row["YearBudget"] = bag[0];
                row["YearActual"] = bag[1];
                row["YearBudgetPrior"] = bag[2];
                row["YearPrior"] = bag[3];
                row["DisplayCode"] = row["Code"];
            }
        }

        static DataRow Touch(DataTable grid, int month, string code, string name, string detail)
        {
            string key = month + "|" + code + "|" + detail;
            foreach (DataRow existing in grid.Rows)
            {
                if (string.Equals(BudgetDb.Str(existing["Key"]), key, StringComparison.OrdinalIgnoreCase))
                    return existing;
            }
            DataRow row = grid.NewRow();
            row["Key"] = key;
            row["Month"] = month;
            row["MonthName"] = BudgetManagementConsts.MonthName(month);
            row["Code"] = code;
            row["Name"] = name;
            row["Detail"] = detail;
            row["GroupCode"] = "";
            row["GroupName"] = "";
            row["AccountCode"] = "";
            row["AccountName"] = "";
            row["ProjectCode"] = "";
            row["ProjectName"] = "";
            row["CostCode"] = "";
            row["CostName"] = "";
            row["ThisAmount"] = 0m;
            row["LastAmount"] = 0m;
            row["ThisQuantity"] = 0m;
            row["LastQuantity"] = 0m;
            row["ThisRate"] = 0m;
            row["LastRate"] = 0m;
            row["BudgetThis"] = 0m;
            row["ActualThis"] = 0m;
            row["BudgetPrior"] = 0m;
            row["ActualPrior"] = 0m;
            row["YearBudget"] = 0m;
            row["YearActual"] = 0m;
            row["YearBudgetPrior"] = 0m;
            row["YearPrior"] = 0m;
            row["Sira"] = 0;
            row["DisplayCode"] = "";
            row["Tone"] = "";
            row["LineKind"] = "";
            grid.Rows.Add(row);
            return row;
        }

        /// <summary>Fark, soldaki değer eksi sağdaki değerdir. Sağ sıfırsa oran boştur.</summary>
        public static void WriteGap(DataRow row, string diffColumn, string rateColumn, decimal current, decimal basis)
        {
            row[diffColumn] = current - basis;
            row[rateColumn] = basis == 0m ? (object)DBNull.Value : (current - basis) / basis;
        }

        /// <summary>Yıllık kapak satırı. Üç fark da yazılır. yearGapBudget ise yıllar bütçeden, değilse fiiliden çıkarılır.</summary>
        public static void WriteYearGaps(DataRow row, decimal selBudget, decimal selActual, decimal cmpBudget, decimal cmpActual, bool yearGapBudget)
        {
            WriteGap(row, "SelDiff", "SelRate", selActual, selBudget);
            WriteGap(row, "CmpDiff", "CmpRate", cmpActual, cmpBudget);
            decimal left = yearGapBudget ? selBudget : selActual;
            decimal right = yearGapBudget ? cmpBudget : cmpActual;
            WriteGap(row, "Diff", "Rate", left, right);
        }

        /// <summary>Ay veya toplam pivot ölçüsü. Kolon adı prefix ve tail ile kurulur.</summary>
        public static void WritePivotMeasures(DataRow target, string prefix, string tail, decimal selBudget, decimal selActual, decimal cmpBudget, decimal cmpActual, bool paired, bool budget)
        {
            if (paired)
            {
                target[prefix + "SelBudget" + tail] = selBudget;
                target[prefix + "SelActual" + tail] = selActual;
                WriteGap(target, prefix + "SelDiff" + tail, prefix + "SelRate" + tail, selActual, selBudget);
                target[prefix + "CmpBudget" + tail] = cmpBudget;
                target[prefix + "CmpActual" + tail] = cmpActual;
                WriteGap(target, prefix + "CmpDiff" + tail, prefix + "CmpRate" + tail, cmpActual, cmpBudget);
                return;
            }
            decimal left = budget ? selBudget : selActual;
            decimal right = budget ? cmpBudget : cmpActual;
            target[prefix + (budget ? "SelBudget" : "SelActual") + tail] = left;
            target[prefix + (budget ? "CmpBudget" : "CmpActual") + tail] = right;
            WriteGap(target, prefix + "Diff" + tail, prefix + "Rate" + tail, left, right);
        }

        static void Finish(DataTable grid)
        {
            foreach (DataRow row in grid.Rows)
            {
                decimal right = BudgetDb.Dec(row["ThisAmount"]);
                if (right == 0m)
                    right = BudgetDb.Dec(row["ThisQuantity"]);
                decimal left = BudgetDb.Dec(row["LastAmount"]);
                if (left == 0m)
                    left = BudgetDb.Dec(row["LastQuantity"]);
                WriteGap(row, "Diff", "Rate", right, left);
            }
            if (grid.Columns.Contains("Key"))
                grid.Columns.Remove("Key");
        }

        static DataTable CompareTable()
        {
            DataTable table = new DataTable("YearCompare");
            table.Columns.Add("Key", typeof(string));
            table.Columns.Add("Month", typeof(int));
            table.Columns.Add("MonthName", typeof(string));
            table.Columns.Add("Code", typeof(string));
            table.Columns.Add("Name", typeof(string));
            table.Columns.Add("Detail", typeof(string));
            foreach (string column in new[] { "GroupCode", "GroupName", "AccountCode", "AccountName", "ProjectCode", "ProjectName", "CostCode", "CostName" })
                table.Columns.Add(column, typeof(string));
            foreach (string name in new[] { "ThisAmount", "LastAmount", "ThisQuantity", "LastQuantity", "ThisRate", "LastRate", "Diff", "Rate", "BudgetThis", "ActualThis", "BudgetPrior", "ActualPrior", "YearBudget", "YearActual", "YearBudgetPrior", "YearPrior" })
                table.Columns.Add(name, typeof(decimal));
            table.Columns.Add("Sira", typeof(int));
            table.Columns.Add("DisplayCode", typeof(string));
            table.Columns.Add("Tone", typeof(string));
            table.Columns.Add("LineKind", typeof(string));
            return table;
        }
    }
}
