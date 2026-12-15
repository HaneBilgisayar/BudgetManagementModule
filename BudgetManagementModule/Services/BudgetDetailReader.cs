using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    using Book = BudgetDetailEngine.Book;
    using Card = BudgetDetailEngine.Card;
    using Fact = BudgetDetailEngine.Fact;

    /// <summary>Bütçe detay raporunun kart, tonaj, kur, gelir ve gider okuması.</summary>
    static class BudgetDetailReader
    {
        internal static void ReadCards(Book book, int companyId)
        {
            DataTable table = BudgetDb.Query("DetailGroups", @"
SELECT ISNULL(BudgetGroupCode, N'') AS Code, ISNULL(BudgetGroupName, N'') AS Name, ISNULL(ExpenseOrderNo, 0) AS Ord
FROM Erp_BudgetMainGroup WITH (NOLOCK)
WHERE CompanyId = @C AND ISNULL(IsDeleted, 0) = 0 AND ISNULL(InUse, 1) = 1",
                BudgetDb.Args("C", companyId));
            foreach (DataRow row in table.Rows)
            {
                string code = BudgetDetailEngine.Norm(BudgetDb.Str(row["Code"]));
                if (code.Length == 0)
                    continue;
                book.Cards.Add(new Card
                {
                    Code = code,
                    Name = BudgetDb.Str(row["Name"]).Trim(),
                    ExpenseOrder = BudgetDb.Int(row["Ord"])
                });
                if (code.StartsWith("GD", StringComparison.OrdinalIgnoreCase) && !book.GdName.ContainsKey(code))
                    book.GdName[code] = BudgetDb.Str(row["Name"]).Trim();
            }
        }

        internal static decimal[] ActualTonnageMonths(int companyId, int year)
        {
            Book book = new Book();
            ReadTonaj(book, companyId, year, true);
            return book.TonajActual;
        }

        static string ActualFrom(string alias, long closeId)
        {
            if (closeId > 0)
                return "FROM Erp_BudgetActualCloseItem i WITH (NOLOCK) INNER JOIN Erp_BudgetActualClose " + alias + " WITH (NOLOCK) ON " + alias + ".RecId = i.CloseId";
            return "FROM Erp_BudgetActualItem i WITH (NOLOCK) INNER JOIN Erp_BudgetActual " + alias + " WITH (NOLOCK) ON " + alias + ".RecId = i.BudgetActualId";
        }

        static string ActualWhere(string alias, long closeId)
        {
            if (closeId > 0)
                return alias + ".RecId = @CloseId AND " + alias + ".CompanyId = @C AND ISNULL(" + alias + ".IsDeleted, 0) = 0 AND ISNULL(i.IsDeleted, 0) = 0";
            return alias + ".CompanyId = @C AND " + alias + ".FiscalYear = @Y AND ISNULL(" + alias + ".IsDeleted, 0) = 0 AND ISNULL(" + alias + ".IsApproved, 0) = 1 AND ISNULL(i.IsDeleted, 0) = 0";
        }

        static Dictionary<string, object> ActualArgs(int companyId, int year, int budgetType, long closeId)
        {
            Dictionary<string, object> args = BudgetDb.Args("C", companyId, "Y", year, "T", budgetType);
            if (closeId > 0)
                args["CloseId"] = closeId;
            return args;
        }

        internal static void ReadTonaj(Book book, int companyId, int year, bool actual, long closeId = 0)
        {
            string sql = actual
                ? @"
SELECT i.FiscalMonth AS Ay, SUM(ISNULL(i.Quantity, 0)) AS Kg
" + ActualFrom("a", closeId) + @"
WHERE " + ActualWhere("a", closeId) + " AND i.ItemType = " + BudgetManagementConsts.ActualItemTonnage + @"
GROUP BY i.FiscalMonth"
                : @"
SELECT l.Ay, SUM(l.Kg) AS Kg
FROM (
    SELECT MONTH(i.StartDate) AS Ay, ISNULL(i.Quantity, 0) AS Kg, i.BudgetId,
           ISNULL(i.ServiceCardId, 0) AS ServiceCardId,
           CASE WHEN ISNULL(i.CurrentAccountId, 0) <> 0 THEN 1 ELSE 0 END AS HasAccount
    FROM Erp_BudgetItem i WITH (NOLOCK)
    INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
    WHERE b.CompanyId = @C AND b.BudgetType = @T
      AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(b.IsCancelled, 0) = 0
      AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsApproved, 0) = 1 AND ISNULL(i.IsCancelled, 0) = 0
      AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
) l
LEFT JOIN (
    SELECT DISTINCT c.BudgetId, ISNULL(c.ServiceCardId, 0) AS ServiceCardId
    FROM Erp_BudgetItem c WITH (NOLOCK)
    INNER JOIN Erp_Budget hb WITH (NOLOCK) ON hb.RecId = c.BudgetId
    WHERE hb.CompanyId = @C AND hb.BudgetType = @T
      AND ISNULL(c.IsDeleted, 0) = 0 AND ISNULL(c.IsCancelled, 0) = 0
      AND ISNULL(c.CurrentAccountId, 0) <> 0
) k ON k.BudgetId = l.BudgetId AND k.ServiceCardId = l.ServiceCardId
WHERE l.HasAccount = 1 OR k.BudgetId IS NULL
GROUP BY l.Ay";
            DataTable table = BudgetDb.Query(actual ? (closeId > 0 ? "DetailTonajC" : "DetailTonajA") : "DetailTonajB", sql,
                ActualArgs(companyId, year, (int)BudgetManagementConsts.SalesBudgetType, closeId));
            decimal[] target = actual ? book.TonajActual : book.TonajBudget;
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                if (month >= 1 && month <= 12)
                    target[month] += BudgetDb.Dec(row["Kg"]);
            }
        }

        internal static void ReadKur(Book book, int companyId, int year, bool actual, long closeId = 0)
        {
            string sql = actual
                ? @"
SELECT i.FiscalMonth AS Ay, ISNULL(i.ForexRate, 0) AS Kur
" + ActualFrom("a", closeId) + @"
LEFT JOIN Meta_Forex f WITH (NOLOCK) ON f.RecId = i.ForexId
WHERE " + ActualWhere("a", closeId) + " AND i.ItemType = " + BudgetManagementConsts.ActualItemForex + @"
  AND ISNULL(f.ForexCode, N'') LIKE N'%EUR%'"
                : @"
SELECT MONTH(i.StartDate) AS Ay, ISNULL(i.ForexRate, 0) AS Kur
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
INNER JOIN Meta_Forex f WITH (NOLOCK) ON f.RecId = i.ForexId
WHERE b.CompanyId = @C AND b.BudgetType = @T
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(b.IsCancelled, 0) = 0
  AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsApproved, 0) = 1 AND ISNULL(i.IsCancelled, 0) = 0
  AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
  AND ISNULL(f.ForexCode, N'') LIKE N'%EUR%'";
            DataTable table = BudgetDb.Query(actual ? (closeId > 0 ? "DetailKurC" : "DetailKurA") : "DetailKurB", sql,
                ActualArgs(companyId, year, (int)BudgetManagementConsts.ForexBudgetType, closeId));
            decimal[] target = actual ? book.KurActual : book.KurBudget;
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                decimal rate = BudgetDb.Dec(row["Kur"]);
                if (month >= 1 && month <= 12 && rate != 0m)
                    target[month] = rate;
            }
        }

        internal static void ReadIncome(Book book, int companyId, int year, bool actual, long closeId = 0, bool signedGd = false)
        {
            string sql = actual
                ? @"
SELECT ISNULL(NULLIF(ag.BudgetGroupCode, N''), ISNULL(i.BudgetGroupCode, N'')) AS GroupCode,
       ISNULL(NULLIF(ag.BudgetGroupName, N''), ISNULL(i.BudgetGroupName, N'')) AS GroupName,
       ISNULL(NULLIF(LTRIM(RTRIM(i.AccountCode)), N''), ISNULL(a.AccountCode, N'')) AS AccountCode,
       ISNULL(NULLIF(LTRIM(RTRIM(i.AccountName)), N''), ISNULL(a.AccountName, N'')) AS AccountName,
       i.FiscalMonth AS Ay,
       SUM(ISNULL(i.Credit, 0) - ISNULL(i.Debit, 0)) AS Amt
" + ActualFrom("h", closeId) + @"
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = i.AccountId
LEFT JOIN Erp_BudgetMainGroup ag WITH (NOLOCK) ON ag.RecId = NULLIF(a.BudgetGroupId, 0) AND ISNULL(ag.IsDeleted, 0) = 0
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
WHERE " + ActualWhere("h", closeId) + " AND i.ItemType IN (" + BudgetManagementConsts.ActualItemIncome + ", " + BudgetManagementConsts.ActualItemExpense + @")
  AND ISNULL(NULLIF(LTRIM(RTRIM(i.AccountCode)), N''), ISNULL(a.AccountCode, N'')) >= N'6'
  AND ISNULL(NULLIF(LTRIM(RTRIM(i.AccountCode)), N''), ISNULL(a.AccountCode, N'')) < N'7'
  AND ISNULL(i.ProjectCode, N'') <> N'" + BudgetManagementConsts.CanteenProjectCode + @"'
  AND ISNULL(p.ProjectCode, N'') <> N'" + BudgetManagementConsts.CanteenProjectCode + @"'
GROUP BY ISNULL(NULLIF(ag.BudgetGroupCode, N''), ISNULL(i.BudgetGroupCode, N'')),
         ISNULL(NULLIF(ag.BudgetGroupName, N''), ISNULL(i.BudgetGroupName, N'')),
         ISNULL(NULLIF(LTRIM(RTRIM(i.AccountCode)), N''), ISNULL(a.AccountCode, N'')),
         ISNULL(NULLIF(LTRIM(RTRIM(i.AccountName)), N''), ISNULL(a.AccountName, N'')),
         i.FiscalMonth"
                : @"
SELECT ISNULL(g.BudgetGroupCode, N'') AS GroupCode, ISNULL(g.BudgetGroupName, N'') AS GroupName,
       ISNULL(a.AccountCode, N'') AS AccountCode, ISNULL(a.AccountName, N'') AS AccountName,
       MONTH(i.StartDate) AS Ay, SUM(ISNULL(i.Amount, 0)) AS Amt
FROM Erp_Budget b WITH (NOLOCK)
INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.AccountId, 0), NULLIF(i.ItemId, 0))
LEFT JOIN Erp_BudgetMainGroup g WITH (NOLOCK) ON g.RecId = a.BudgetGroupId AND ISNULL(g.IsDeleted, 0) = 0
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
WHERE b.CompanyId = @C AND b.BudgetType = @T AND (" + LedgerBudgetSide.IncomeSql("b") + " OR " + LedgerBudgetSide.ExpenseSql("b") + @")
  AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
  AND a.AccountCode >= N'6' AND a.AccountCode < N'7'
  AND ISNULL(p.ProjectCode, N'') <> N'" + BudgetManagementConsts.CanteenProjectCode + @"'
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1
  AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0 AND ISNULL(i.IsApproved, 0) = 1
GROUP BY ISNULL(g.BudgetGroupCode, N''), ISNULL(g.BudgetGroupName, N''),
         ISNULL(a.AccountCode, N''), ISNULL(a.AccountName, N''), MONTH(i.StartDate)";
            DataTable table = BudgetDb.Query(actual ? (closeId > 0 ? "DetailIncomeC" : "DetailIncomeA") : "DetailIncomeB", sql,
                ActualArgs(companyId, year, (int)BudgetManagementConsts.GLAccountBudgetType, actual ? closeId : 0));
            foreach (DataRow row in table.Rows)
                AbsorbIncome(book, row, actual, signedGd);
        }

        static void AbsorbIncome(Book book, DataRow row, bool actual, bool signedGd)
        {
            int month = BudgetDb.Int(row["Ay"]);
            if (month < 1 || month > 12)
                return;
            string group = BudgetDetailEngine.Norm(BudgetDb.Str(row["GroupCode"]));
            string account = BudgetDb.Str(row["AccountCode"]).Trim();
            string accountName = BudgetDb.Str(row["AccountName"]).Trim();
            string groupName = BudgetDb.Str(row["GroupName"]).Trim();
            decimal amount = BudgetDb.Dec(row["Amt"]);
            if (!BudgetCdTypeRules.Digits(account).StartsWith("6", StringComparison.Ordinal))
                return;
            if (group.StartsWith("GÇ", StringComparison.OrdinalIgnoreCase))
                return;
            if (group.StartsWith("GD", StringComparison.OrdinalIgnoreCase) && BudgetCdTypeRules.Digits(account).StartsWith("6", StringComparison.Ordinal))
            {
                decimal gd = actual ? -amount : amount;
                AddBag(book, group, groupName, month, gd, actual);
                if (!BudgetDetailEngine.KeepIncome(account))
                    return;
            }
            else if (BudgetDetailEngine.IsReturn(account))
            {
                Fact contra = FindFact(book.Contra, group, groupName, account, accountName, "", "");
                (actual ? contra.Actual : contra.Budget)[month] += Math.Abs(amount);
                return;
            }
            else if (!BudgetDetailEngine.KeepIncome(account) || !BudgetDetailEngine.IsGlOrGd(group))
                return;
            Fact fact = FindFact(book.Income, group, groupName, account, accountName, "", "");
            (actual ? fact.Actual : fact.Budget)[month] += amount;
        }

        static string ProjectIn(IDictionary<string, object> args, IReadOnlyCollection<string> projects, string column)
        {
            return " AND " + column + " IN (" + BudgetSql.Codes(args, projects, "Pc") + ")";
        }

        static string AccountGroupWins(string accountCode)
        {
            string folded = "REPLACE(REPLACE(ISNULL(" + accountCode + ", N''), N'Ç', N'C'), N'ç', N'c')";
            return folded + " IN (N'GC33', N'GC34')";
        }

        static string ExpenseGroupSql(string accountCode, string accountName, string otherCode, string otherName, bool alias)
        {
            string wins = AccountGroupWins(accountCode);
            string code = "CASE WHEN " + wins + " THEN ISNULL(" + accountCode + ", N'') ELSE ISNULL(" + otherCode + ", N'') END";
            string name = "CASE WHEN " + wins + " THEN ISNULL(" + accountName + ", N'') ELSE ISNULL(" + otherName + ", N'') END";
            if (!alias)
                return code + ", " + name;
            return code + " AS GroupCode, " + name + " AS GroupName";
        }

        internal static void ReadExpense(Book book, int companyId, int year, bool actual, IReadOnlyCollection<string> expenseProjects, bool signedGc, long closeId = 0)
        {
            string actualGroup = ExpenseGroupSql("ag.BudgetGroupCode", "ag.BudgetGroupName", "i.BudgetGroupCode", "i.BudgetGroupName", true);
            string actualGroupBy = ExpenseGroupSql("ag.BudgetGroupCode", "ag.BudgetGroupName", "i.BudgetGroupCode", "i.BudgetGroupName", false);
            string budgetGroup = ExpenseGroupSql("ag.BudgetGroupCode", "ag.BudgetGroupName", "g.BudgetGroupCode", "g.BudgetGroupName", true);
            string budgetGroupBy = ExpenseGroupSql("ag.BudgetGroupCode", "ag.BudgetGroupName", "g.BudgetGroupCode", "g.BudgetGroupName", false);
            Dictionary<string, object> args = BudgetDb.Args("C", companyId, "Y", year, "T", (int)BudgetManagementConsts.GLAccountBudgetType);
            string canteen = "N'" + BudgetManagementConsts.CanteenProjectCode + "'";
            string projectColumn = actual ? "ISNULL(i.ProjectCode, N'')" : "ISNULL(p.ProjectCode, N'')";
            string projectFilter = expenseProjects != null
                ? ProjectIn(args, expenseProjects, projectColumn)
                : " AND " + projectColumn + " <> " + canteen
                    + (actual
                        ? " AND ISNULL(p.ProjectCode, N'') <> " + canteen
                            + " AND ISNULL(NULLIF(LTRIM(RTRIM(i.AccountCode)), N''), ISNULL(a.AccountCode, N'')) NOT LIKE N'" + BudgetManagementConsts.CanteenProjectCode + "%'"
                        : string.Empty);
            bool noteProjects = expenseProjects == null && closeId == 0;
            string projectSelect = noteProjects ? "LTRIM(RTRIM(" + projectColumn + ")) AS ProjectCode," : "";
            string projectGroup = noteProjects ? "LTRIM(RTRIM(" + projectColumn + "))," : "";
            if (noteProjects)
                book.ProjectsKnown = true;
            string sql = actual
                ? @"
SELECT MIN(ISNULL(i.ItemOrderNo, 0)) AS Ord,
       ISNULL(i.CostCenterCode, N'') AS CostCode, ISNULL(i.CostCenterName, N'') AS CostName,
       " + projectSelect + @"
       " + actualGroup + @",
       ISNULL(NULLIF(LTRIM(RTRIM(i.AccountCode)), N''), ISNULL(a.AccountCode, N'')) AS AccountCode,
       ISNULL(NULLIF(LTRIM(RTRIM(i.AccountName)), N''), ISNULL(a.AccountName, N'')) AS AccountName,
       i.FiscalMonth AS Ay, SUM(ISNULL(i.Debit, 0) - ISNULL(i.Credit, 0)) AS Amt
" + ActualFrom("h", closeId) + @"
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = i.AccountId
LEFT JOIN Erp_BudgetMainGroup ag WITH (NOLOCK) ON ag.RecId = NULLIF(a.BudgetGroupId, 0) AND ISNULL(ag.IsDeleted, 0) = 0
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
WHERE " + ActualWhere("h", closeId) + " AND i.ItemType = " + BudgetManagementConsts.ActualItemExpense + @"
  " + projectFilter + @"
  AND ISNULL(NULLIF(LTRIM(RTRIM(i.AccountCode)), N''), ISNULL(a.AccountCode, N'')) >= N'7'
  AND ISNULL(NULLIF(LTRIM(RTRIM(i.AccountCode)), N''), ISNULL(a.AccountCode, N'')) < N'8'
GROUP BY ISNULL(i.CostCenterCode, N''), ISNULL(i.CostCenterName, N''),
         " + projectGroup + @"
         " + actualGroupBy + @",
         ISNULL(NULLIF(LTRIM(RTRIM(i.AccountCode)), N''), ISNULL(a.AccountCode, N'')),
         ISNULL(NULLIF(LTRIM(RTRIM(i.AccountName)), N''), ISNULL(a.AccountName, N'')),
         i.FiscalMonth"
                : @"
SELECT MIN(ISNULL(i.ItemOrderNo, 0)) AS Ord,
       ISNULL(c.CostCenterCode, N'') AS CostCode, ISNULL(c.CostCenterName, N'') AS CostName,
       " + projectSelect + @"
       " + budgetGroup + @",
       ISNULL(a.AccountCode, N'') AS AccountCode, ISNULL(a.AccountName, N'') AS AccountName,
       MONTH(i.StartDate) AS Ay, SUM(ISNULL(i.Amount, 0)) AS Amt
FROM Erp_Budget b WITH (NOLOCK)
INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.AccountId, 0), NULLIF(i.ItemId, 0))
LEFT JOIN Erp_CostCenter c WITH (NOLOCK) ON c.RecId = i.CostCenterId
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
LEFT JOIN Erp_BudgetMainGroup g WITH (NOLOCK) ON g.RecId = c.BudgetGroupId AND ISNULL(g.IsDeleted, 0) = 0
LEFT JOIN Erp_BudgetMainGroup ag WITH (NOLOCK) ON ag.RecId = NULLIF(a.BudgetGroupId, 0) AND ISNULL(ag.IsDeleted, 0) = 0
WHERE b.CompanyId = @C AND b.BudgetType = @T AND " + LedgerBudgetSide.ExpenseSql("b") + @"
  AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
  AND a.AccountCode >= N'7' AND a.AccountCode < N'8'
  " + projectFilter + @"
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1
  AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0 AND ISNULL(i.IsApproved, 0) = 1
GROUP BY ISNULL(c.CostCenterCode, N''), ISNULL(c.CostCenterName, N''),
         " + projectGroup + @"
         " + budgetGroupBy + @",
         ISNULL(a.AccountCode, N''), ISNULL(a.AccountName, N''), MONTH(i.StartDate)";
            if (actual && closeId > 0)
                args["CloseId"] = closeId;
            DataTable table = BudgetDb.Query(actual ? (closeId > 0 ? "DetailExpenseC" : "DetailExpenseA") : "DetailExpenseB", sql, args);
            foreach (DataRow row in table.Rows)
            {
                string project = noteProjects ? BudgetDb.Str(row["ProjectCode"]).Trim() : null;
                if (noteProjects)
                    NoteProject(book, project);
                AbsorbExpense(book, row, actual, project);
            }
        }

        static void NoteProject(Book book, string code)
        {
            code = (code ?? "").Trim();
            if (code.Length == 0)
                return;
            for (int i = 0; i < book.ProjectCodes.Count; i++)
            {
                if (book.ProjectCodes[i].Equals(code, StringComparison.OrdinalIgnoreCase))
                    return;
            }
            book.ProjectCodes.Add(code);
        }

        static void AbsorbExpense(Book book, DataRow row, bool actual, string project)
        {
            int month = BudgetDb.Int(row["Ay"]);
            if (month < 1 || month > 12)
                return;
            string group = BudgetDetailEngine.Norm(BudgetDb.Str(row["GroupCode"]));
            decimal amount = BudgetDb.Dec(row["Amt"]);
            PlaceExpenseGroup(
                book.Expense,
                group,
                BudgetDb.Str(row["GroupName"]).Trim(),
                BudgetDb.Str(row["AccountCode"]).Trim(),
                BudgetDb.Str(row["AccountName"]).Trim(),
                BudgetDb.Str(row["CostCode"]).Trim(),
                BudgetDb.Str(row["CostName"]).Trim(),
                month,
                amount,
                actual,
                BudgetDb.Int(row["Ord"]));
            if (string.IsNullOrEmpty(project) || !group.StartsWith("GÇ", StringComparison.OrdinalIgnoreCase))
                return;
            List<Fact> side;
            if (!book.ExpenseByProject.TryGetValue(project, out side))
            {
                side = new List<Fact>();
                book.ExpenseByProject[project] = side;
            }
            PlaceExpenseGroup(
                side,
                group,
                BudgetDb.Str(row["GroupName"]).Trim(),
                BudgetDb.Str(row["AccountCode"]).Trim(),
                BudgetDb.Str(row["AccountName"]).Trim(),
                BudgetDb.Str(row["CostCode"]).Trim(),
                BudgetDb.Str(row["CostName"]).Trim(),
                month,
                amount,
                actual,
                BudgetDb.Int(row["Ord"]));
        }

        static void PlaceExpenseGroup(List<Fact> list, string group, string groupName, string account, string accountName, string cost, string costName, int month, decimal amount, bool actual, int order)
        {
            if (month < 1 || month > 12 || !group.StartsWith("GÇ", StringComparison.OrdinalIgnoreCase))
                return;
            Fact fact = FindFact(list, group, groupName, account, accountName, cost, costName);
            if (order > 0 && order < fact.Order)
                fact.Order = order;
            (actual ? fact.Actual : fact.Budget)[month] += amount;
        }

        internal static Fact FindFact(List<Fact> list, string group, string groupName, string account, string accountName, string cost, string costName)
        {
            foreach (Fact fact in list)
            {
                if ((fact.Group + "|" + fact.Cost + "|" + fact.Account).Equals(group + "|" + cost + "|" + account, StringComparison.OrdinalIgnoreCase)
                    && (string.IsNullOrEmpty(cost) || fact.Cost.Equals(cost, StringComparison.OrdinalIgnoreCase)))
                {
                    if (fact.GroupName.Length == 0)
                        fact.GroupName = groupName;
                    if (fact.AccountName.Length == 0)
                        fact.AccountName = accountName;
                    if (fact.CostName.Length == 0)
                        fact.CostName = costName;
                    return fact;
                }
            }
            Fact created = new Fact
            {
                Group = group,
                GroupName = groupName,
                Account = account,
                AccountName = accountName,
                Cost = cost,
                CostName = costName
            };
            list.Add(created);
            return created;
        }

        static void AddBag(Book book, string code, string name, int month, decimal amount, bool actual)
        {
            code = BudgetDetailEngine.Norm(code);
            Dictionary<string, decimal[]> bag = actual ? book.GdActual : book.GdBudget;
            decimal[] months;
            if (!bag.TryGetValue(code, out months))
            {
                months = new decimal[13];
                bag[code] = months;
            }
            months[month] += amount;
            if (!string.IsNullOrEmpty(name) && !book.GdName.ContainsKey(code))
                book.GdName[code] = name;
        }

        internal static string[] ExpenseProjectCodes(int companyId, int year)
        {
            DataTable table = BudgetDb.Query("DetailProjects", @"
SELECT DISTINCT Code FROM (
    SELECT LTRIM(RTRIM(ISNULL(p.ProjectCode, N''))) AS Code
    FROM Erp_Budget b WITH (NOLOCK)
    INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
    LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
    WHERE b.CompanyId = @C AND b.BudgetType = @T AND " + LedgerBudgetSide.ExpenseSql("b") + @"
      AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
      AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(i.IsDeleted, 0) = 0
    UNION
    SELECT LTRIM(RTRIM(ISNULL(i.ProjectCode, N'')))
    FROM Erp_BudgetActualItem i WITH (NOLOCK)
    INNER JOIN Erp_BudgetActual h WITH (NOLOCK) ON h.RecId = i.BudgetActualId
    WHERE h.CompanyId = @C AND h.FiscalYear = @Y AND i.ItemType = " + BudgetManagementConsts.ActualItemExpense + @"
      AND ISNULL(h.IsDeleted, 0) = 0 AND ISNULL(i.IsDeleted, 0) = 0
) x WHERE Code <> N''", BudgetDb.Args("C", companyId, "Y", year, "T", (int)BudgetManagementConsts.GLAccountBudgetType));
            List<string> codes = new List<string>();
            foreach (DataRow row in table.Rows)
            {
                string code = BudgetDb.Str(row["Code"]).Trim();
                if (code.Length > 0)
                    codes.Add(code);
            }
            return codes.ToArray();
        }
    }
}
