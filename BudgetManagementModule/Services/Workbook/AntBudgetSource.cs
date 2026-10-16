using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services.Workbook
{
    /// <summary>ANT sayfalarının bütçe satırı (ay kırılımlı tutar).</summary>
    public sealed class AntBudgetLine
    {
        public string ProjectCode = string.Empty;
        public string ProjectName = string.Empty;
        public string GroupCode = string.Empty;
        public string GroupName = string.Empty;
        public string CostCenterCode = string.Empty;
        public string CostCenterName = string.Empty;
        public string AccountCode = string.Empty;
        public string AccountName = string.Empty;
        public int Month;
        public decimal Amount;
    }

    /// <summary>Sayfa proje kartı; bütçe satırı olmasa da sekme açılır.</summary>
    public sealed class AntBudgetProject
    {
        public string Code = string.Empty;
        public string Name = string.Empty;
        public string Title => Code.Length == 0 ? Name : (Name.Length == 0 ? Code : Code + " " + Name);
    }

    /// <summary>ANT raporlarının kapalı proje listesi ve hesap aralıkları. 6800 hiçbir listede yoktur.</summary>
    public static class AntBudgetDefs
    {
        public static readonly string[] YonetimProjects = { "6100", "6900" };
        public static readonly string[] HizmetProjects = { "6200", "6300", "6400", "6500", "6600" };
        public static readonly string[] SatisProjects = { "6700" };
        public static readonly string[] GrupProjects =
        {
            "6100", "6200", "6300", "6400", "6500", "6600", "6700", "6900"
        };

        public static void Range(AntBudgetKind kind, out string[] projects, out string accountFrom, out string accountTo)
        {
            switch (kind)
            {
                case AntBudgetKind.Yonetim:
                    projects = YonetimProjects;
                    accountFrom = "770";
                    accountTo = "780";
                    return;
                case AntBudgetKind.Hizmet740:
                    projects = HizmetProjects;
                    accountFrom = "740";
                    accountTo = "750";
                    return;
                case AntBudgetKind.Satis:
                    projects = SatisProjects;
                    accountFrom = "760";
                    accountTo = "770";
                    return;
                default:
                    projects = GrupProjects;
                    accountFrom = string.Empty;
                    accountTo = string.Empty;
                    return;
            }
        }
    }

    /// <summary>
    /// ANT-YÖNETİM / HİZMET 740 / SATIŞ / GRUP ortak okuma.
    /// Tip 2, BudgetNo GD01%, hesap COALESCE(AccountId, ItemId), ay = MONTH(StartDate).
    /// </summary>
    public static class AntBudgetSource
    {
        public static List<AntBudgetLine> LinesForKind(int companyId, int year, AntBudgetKind kind)
        {
            if (kind == AntBudgetKind.Grup)
                return LinesGrup(companyId, year);
            AntBudgetDefs.Range(kind, out string[] projects, out string from, out string to);
            return Lines(companyId, year, projects, from, to);
        }

        /// <summary>Üç parçayı ayrı okur; satırlar ay ay birleşik listede kalır (toplam sekmesinde grup+çeşit+hesap birleşir).</summary>
        public static List<AntBudgetLine> LinesGrup(int companyId, int year)
        {
            List<AntBudgetLine> all = new List<AntBudgetLine>();
            all.AddRange(Lines(companyId, year, AntBudgetDefs.YonetimProjects, "770", "780"));
            all.AddRange(Lines(companyId, year, AntBudgetDefs.HizmetProjects, "740", "750"));
            all.AddRange(Lines(companyId, year, AntBudgetDefs.SatisProjects, "760", "770"));
            return all;
        }

        /// <summary>ANT-HİZMET 740 aylık toplam (tüm projeler). Kapak İcmal hizmet satırı için.</summary>
        public static decimal[] HizmetMonthlyTotal(int companyId, int year)
        {
            decimal[] months = new decimal[13];
            foreach (AntBudgetLine line in Lines(companyId, year, AntBudgetDefs.HizmetProjects, "740", "750"))
            {
                if (line.Month >= 1 && line.Month <= 12)
                    months[line.Month] += line.Amount;
            }
            return months;
        }

        public static List<AntBudgetProject> Projects(int companyId, IReadOnlyList<string> projectCodes)
        {
            if (projectCodes == null || projectCodes.Count == 0)
                return new List<AntBudgetProject>();

            string inList = InList(projectCodes);
            string sql = @"
SELECT ISNULL(p.ProjectCode, N'') AS ProjectCode, ISNULL(p.ProjectName, N'') AS ProjectName
FROM dbo.Erp_Project AS p WITH (NOLOCK)
WHERE p.CompanyId = @CompanyId
  AND ISNULL(p.IsDeleted, 0) = 0
  AND p.ProjectCode IN (" + inList + @")
ORDER BY p.ProjectCode";

            Dictionary<string, AntBudgetProject> found = BudgetDb.Query("AntProjects", sql, BudgetDb.Args("CompanyId", companyId))
                .Rows.Cast<DataRow>()
                .Select(r => new AntBudgetProject
                {
                    Code = BudgetDb.Str(r["ProjectCode"]).Trim(),
                    Name = BudgetDb.Str(r["ProjectName"]).Trim()
                })
                .Where(p => p.Code.Length > 0)
                .ToDictionary(p => p.Code, StringComparer.OrdinalIgnoreCase);

            List<AntBudgetProject> list = new List<AntBudgetProject>();
            foreach (string code in projectCodes)
            {
                string key = (code ?? string.Empty).Trim();
                if (key.Length == 0)
                    continue;
                if (found.TryGetValue(key, out AntBudgetProject project))
                    list.Add(project);
                else
                    list.Add(new AntBudgetProject { Code = key, Name = key });
            }
            return list;
        }

        public static List<AntBudgetLine> Lines(int companyId, int year, IReadOnlyList<string> projectCodes, string accountFrom, string accountTo)
        {
            if (projectCodes == null || projectCodes.Count == 0)
                return new List<AntBudgetLine>();

            string inList = InList(projectCodes);
            string sql = @"
SELECT ISNULL(p.ProjectCode, N'') AS ProjectCode,
       ISNULL(p.ProjectName, N'') AS ProjectName,
       ISNULL(g.BudgetGroupCode, N'') AS GroupCode,
       ISNULL(g.BudgetGroupName, N'') AS GroupName,
       ISNULL(c.CostCenterCode, N'') AS CostCenterCode,
       ISNULL(c.CostCenterName, N'') AS CostCenterName,
       ISNULL(a.AccountCode, N'') AS AccountCode,
       ISNULL(a.AccountName, N'') AS AccountName,
       MONTH(i.StartDate) AS Mon,
       SUM(ISNULL(i.Amount, 0)) AS Amount
FROM dbo.Erp_Budget AS b WITH (NOLOCK)
INNER JOIN dbo.Erp_BudgetItem AS i WITH (NOLOCK) ON i.BudgetId = b.RecId
INNER JOIN dbo.Erp_Project AS p WITH (NOLOCK) ON p.RecId = i.ProjectId
INNER JOIN dbo.Erp_GLAccount AS a WITH (NOLOCK)
    ON a.RecId = COALESCE(NULLIF(i.AccountId, 0), i.ItemId)
LEFT JOIN dbo.Erp_CostCenter AS c WITH (NOLOCK) ON c.RecId = i.CostCenterId
LEFT JOIN dbo.Erp_BudgetMainGroup AS g WITH (NOLOCK)
    ON g.RecId = COALESCE(NULLIF(a.BudgetGroupId, 0), NULLIF(c.BudgetGroupId, 0))
   AND ISNULL(g.IsDeleted, 0) = 0
WHERE b.CompanyId = @CompanyId
  AND b.BudgetType = @BudgetType
  AND b.BudgetNo LIKE N'GD01%'
  AND p.ProjectCode IN (" + inList + @")
  AND p.ProjectCode <> N'6800'
  AND a.AccountCode >= @AccountFrom
  AND a.AccountCode < @AccountTo
  AND i.StartDate >= @YearStart
  AND i.StartDate < @YearEnd
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(i.IsDeleted, 0) = 0
  AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0
  AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(i.IsApproved, 0) = 1
GROUP BY p.ProjectCode, p.ProjectName,
         g.BudgetGroupCode, g.BudgetGroupName,
         c.CostCenterCode, c.CostCenterName,
         a.AccountCode, a.AccountName,
         MONTH(i.StartDate)";

            DateTime yearStart = new DateTime(year, 1, 1);
            DateTime yearEnd = new DateTime(year + 1, 1, 1);
            return BudgetDb.Query("AntBudgetLines", sql, BudgetDb.Args(
                    "CompanyId", companyId,
                    "BudgetType", BudgetManagementConsts.GLAccountBudgetType,
                    "AccountFrom", accountFrom ?? string.Empty,
                    "AccountTo", accountTo ?? string.Empty,
                    "YearStart", yearStart,
                    "YearEnd", yearEnd))
                .Rows.Cast<DataRow>()
                .Select(r => new AntBudgetLine
                {
                    ProjectCode = BudgetDb.Str(r["ProjectCode"]).Trim(),
                    ProjectName = BudgetDb.Str(r["ProjectName"]).Trim(),
                    GroupCode = BudgetDb.Str(r["GroupCode"]).Trim(),
                    GroupName = BudgetDb.Str(r["GroupName"]).Trim(),
                    CostCenterCode = BudgetDb.Str(r["CostCenterCode"]).Trim(),
                    CostCenterName = BudgetDb.Str(r["CostCenterName"]).Trim(),
                    AccountCode = BudgetDb.Str(r["AccountCode"]).Trim(),
                    AccountName = BudgetDb.Str(r["AccountName"]).Trim(),
                    Month = BudgetDb.Int(r["Mon"]),
                    Amount = BudgetDb.Dec(r["Amount"])
                })
                .Where(l => l.Month >= 1 && l.Month <= 12)
                .ToList();
        }

        static string InList(IReadOnlyList<string> codes)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < codes.Count; i++)
            {
                if (i > 0)
                    sb.Append(", ");
                sb.Append('N').Append('\'').Append((codes[i] ?? string.Empty).Replace("'", "''")).Append('\'');
            }
            return sb.Length == 0 ? "N''" : sb.ToString();
        }
    }
}
