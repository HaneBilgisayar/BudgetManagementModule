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
    public sealed class StaffTransferLine
    {
        public int ProjectId { get; set; }
        public string ProjectName { get; set; }
        public int DepartmentCount { get; set; }
        public int ManDays { get; set; }
        public int DaysInMonth { get; set; }
        public int ActualPax { get; set; }
        public string Note { get; set; }
    }

    /// <summary>
    /// Günlük personel çizelgesi okuma/yazma ve ay sonu fiili kişi aktarımı.
    /// </summary>
    public static class StaffCheckInService
    {
        public static string DayColumn(int day)
        {
            return "Day" + day.ToString("00", CultureInfo.InvariantCulture);
        }

        /// <summary>Kolonlar: DepartmentId, Day01..Day31.</summary>
        public static DataTable ReadMonth(int year, int month)
        {
            string days = string.Join(", ", Enumerable.Range(1, 31).Select(d => "ISNULL(" + DayColumn(d) + ", 0) AS " + DayColumn(d)));
            return BudgetDb.Query("StaffMonth", @"
SELECT DepartmentId, " + days + @"
FROM Erp_DailyStaffCheckIn WITH (NOLOCK)
WHERE CompanyId = @CompanyId AND FiscalYear = @Year AND FiscalMonth = @Month AND ISNULL(IsDeleted, 0) = 0",
                BudgetDb.Args("CompanyId", BudgetDb.CompanyId, "Year", year, "Month", month));
        }

        /// <summary>Departman bazında ayın tüm günlerini yazar. Anahtar: DepartmentId, değer: 31 elemanlı dizi (0 = 1. gün).</summary>
        public static string SaveMonth(int year, int month, IDictionary<int, int[]> departments)
        {
            if (departments == null || departments.Count == 0)
                return null;

            StringBuilder sb = new StringBuilder();
            string dayColumns = string.Join(", ", Enumerable.Range(1, 31).Select(DayColumn));
            sb.AppendLine("DECLARE @Rows TABLE (DepartmentId INT, " + string.Join(", ", Enumerable.Range(1, 31).Select(d => DayColumn(d) + " INT")) + ");");
            foreach (KeyValuePair<int, int[]> item in departments)
                sb.AppendLine("INSERT INTO @Rows VALUES (" + item.Key + ", " + string.Join(", ", Enumerable.Range(0, 31).Select(i => Math.Max(0, i < item.Value.Length ? item.Value[i] : 0))) + ");");
            sb.AppendLine(@"
UPDATE s SET " + string.Join(", ", Enumerable.Range(1, 31).Select(d => DayColumn(d) + " = r." + DayColumn(d))) + @",
       IsDeleted = 0, UpdatedAt = GETDATE(), UpdatedBy = @UserId
FROM Erp_DailyStaffCheckIn s
INNER JOIN @Rows r ON r.DepartmentId = s.DepartmentId
WHERE s.CompanyId = @CompanyId AND s.FiscalYear = @Year AND s.FiscalMonth = @Month;

INSERT INTO Erp_DailyStaffCheckIn (CompanyId, DepartmentId, FiscalYear, FiscalMonth, " + dayColumns + @", IsDeleted, InsertedAt, InsertedBy)
SELECT @CompanyId, r.DepartmentId, @Year, @Month, " + string.Join(", ", Enumerable.Range(1, 31).Select(d => "r." + DayColumn(d))) + @", 0, GETDATE(), @UserId
FROM @Rows r
WHERE (" + string.Join(" + ", Enumerable.Range(1, 31).Select(d => "r." + DayColumn(d))) + @") > 0
  AND NOT EXISTS (SELECT 1 FROM Erp_DailyStaffCheckIn s WHERE s.CompanyId = @CompanyId AND s.FiscalYear = @Year AND s.FiscalMonth = @Month AND s.DepartmentId = r.DepartmentId);");
            return BudgetDb.Execute(sb.ToString(), BudgetDb.Args("CompanyId", BudgetDb.CompanyId, "UserId", BudgetDb.UserId, "Year", year, "Month", month));
        }

        /// <summary>Tek günün departman kişi sayılarını yazar.</summary>
        public static string SaveDay(DateTime date, IDictionary<int, int> counts)
        {
            if (counts == null || counts.Count == 0)
                return null;

            string column = DayColumn(date.Day);
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("DECLARE @Rows TABLE (DepartmentId INT, Pax INT);");
            foreach (KeyValuePair<int, int> item in counts)
                sb.AppendLine("INSERT INTO @Rows VALUES (" + item.Key + ", " + Math.Max(0, item.Value) + ");");
            sb.AppendLine(@"
UPDATE s SET " + column + @" = r.Pax, IsDeleted = 0, UpdatedAt = GETDATE(), UpdatedBy = @UserId
FROM Erp_DailyStaffCheckIn s
INNER JOIN @Rows r ON r.DepartmentId = s.DepartmentId
WHERE s.CompanyId = @CompanyId AND s.FiscalYear = @Year AND s.FiscalMonth = @Month;

INSERT INTO Erp_DailyStaffCheckIn (CompanyId, DepartmentId, FiscalYear, FiscalMonth, " + column + @", IsDeleted, InsertedAt, InsertedBy)
SELECT @CompanyId, r.DepartmentId, @Year, @Month, r.Pax, 0, GETDATE(), @UserId
FROM @Rows r
WHERE r.Pax > 0
  AND NOT EXISTS (SELECT 1 FROM Erp_DailyStaffCheckIn s WHERE s.CompanyId = @CompanyId AND s.FiscalYear = @Year AND s.FiscalMonth = @Month AND s.DepartmentId = r.DepartmentId);");
            return BudgetDb.Execute(sb.ToString(), BudgetDb.Args("CompanyId", BudgetDb.CompanyId, "UserId", BudgetDb.UserId, "Year", date.Year, "Month", date.Month));
        }

        /// <summary>
        /// Ay sonu önizleme: proje bazında adam-gün toplamı / ayın gün sayısı (yukarı yuvarlama, AwayFromZero).
        /// Projesi olmayan departmanlar "proje yok" notuyla ayrı satırda gösterilir ve yazılmaz.
        /// </summary>
        public static List<StaffTransferLine> Preview(int year, int month)
        {
            int daysInMonth = DateTime.DaysInMonth(year, month);
            Dictionary<int, DataRow> departments = BudgetLookupData.ById(BudgetLookupData.Departments());
            Dictionary<int, DataRow> projects = BudgetLookupData.ById(BudgetLookupData.Projects());

            Dictionary<int, StaffTransferLine> byProject = new Dictionary<int, StaffTransferLine>();
            List<StaffTransferLine> withoutProject = new List<StaffTransferLine>();
            foreach (DataRow row in ReadMonth(year, month).Rows)
            {
                int manDays = Enumerable.Range(1, daysInMonth).Sum(d => BudgetDb.Int(row[DayColumn(d)]));
                if (manDays <= 0)
                    continue;

                int departmentId = BudgetDb.Int(row["DepartmentId"]);
                departments.TryGetValue(departmentId, out DataRow department);
                int projectId = department != null ? BudgetDb.Int(department["ProjectId"]) : 0;
                if (projectId <= 0 || !projects.ContainsKey(projectId))
                {
                    withoutProject.Add(new StaffTransferLine
                    {
                        ProjectName = department != null ? BudgetDb.Str(department["Display"]) : departmentId.ToString(CultureInfo.InvariantCulture),
                        DepartmentCount = 1,
                        ManDays = manDays,
                        DaysInMonth = daysInMonth,
                        Note = SLanguage.GetString("proje yok")
                    });
                    continue;
                }

                if (!byProject.TryGetValue(projectId, out StaffTransferLine line))
                {
                    line = new StaffTransferLine { ProjectId = projectId, ProjectName = BudgetDb.Str(projects[projectId]["Display"]), DaysInMonth = daysInMonth };
                    byProject[projectId] = line;
                }
                line.DepartmentCount++;
                line.ManDays += manDays;
            }

            foreach (StaffTransferLine line in byProject.Values)
                line.ActualPax = (int)decimal.Round((decimal)line.ManDays / daysInMonth, 0, MidpointRounding.AwayFromZero);

            return byProject.Values.OrderBy(l => l.ProjectName).Concat(withoutProject).ToList();
        }

        /// <summary>Önizlenen proje satırlarının fiili kişi sayısını ilgili ayın proje kişi sayısı bütçe satırına yazar.</summary>
        public static string Transfer(int year, int month, IEnumerable<StaffTransferLine> lines)
        {
            List<StaffTransferLine> valid = lines.Where(l => l.ProjectId > 0).ToList();
            if (valid.Count == 0)
                return SLanguage.GetString("Aktarılacak proje satırı yok.");

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("DECLARE @Pax TABLE (ProjectId INT, ActualPax INT);");
            foreach (StaffTransferLine line in valid)
                sb.AppendLine("INSERT INTO @Pax VALUES (" + line.ProjectId + ", " + line.ActualPax + ");");
            sb.AppendLine(@"
DECLARE @BudgetNo NVARCHAR(25) = CONVERT(NVARCHAR(25), @Year * 100 + @Month);
DECLARE @Start DATETIME = DATEFROMPARTS(@Year, @Month, 1);
DECLARE @End DATETIME = EOMONTH(@Start);

IF NOT EXISTS (SELECT 1 FROM Erp_Budget WHERE CompanyId = @CompanyId AND BudgetType = @BudgetType AND BudgetNo = @BudgetNo AND ISNULL(IsDeleted, 0) = 0)
    INSERT INTO Erp_Budget (CompanyId, BudgetType, BudgetNo, StartDate, EndDate, Explanation, IsChecked, IsApproved, ApprovedAt, ApprovedBy, IsLocked, IsClosed, IsCancelled, IsDeleted, ControlCode, InsertedAt, InsertedBy)
    VALUES (@CompanyId, @BudgetType, @BudgetNo, @Start, @End, LEFT(@Explanation + N' - ' + @BudgetNo, 100), 0, 1, GETDATE(), @UserId, 0, 0, 0, 0, 0, GETDATE(), @UserId);

DECLARE @BudgetId BIGINT = (SELECT MIN(RecId) FROM Erp_Budget WHERE CompanyId = @CompanyId AND BudgetType = @BudgetType AND BudgetNo = @BudgetNo AND ISNULL(IsDeleted, 0) = 0);

UPDATE i SET ActualPax = p.ActualPax, UpdatedAt = GETDATE(), UpdatedBy = @UserId
FROM Erp_BudgetItem i
INNER JOIN @Pax p ON p.ProjectId = i.ProjectId
WHERE i.BudgetId = @BudgetId AND ISNULL(i.IsDeleted, 0) = 0 AND i.Pax IS NOT NULL
  AND i.AccountId IS NULL AND i.CostCenterId IS NULL AND i.DepartmentId IS NULL;

INSERT INTO Erp_BudgetItem (BudgetId, StartDate, EndDate, ProjectId, Amount, Quantity, Pax, ActualPax, CDType, Explanation, ItemOrderNo,
                            IsDeleted, IsCancelled, IsApproved, ApprovedAt, ApprovedBy, ControlCode, InsertedAt, InsertedBy)
SELECT @BudgetId, @Start, @End, p.ProjectId, 0, 0, 0, p.ActualPax, 1, LEFT(N'Kişi sayısı / ' + ISNULL(pr.ProjectCode, N''), 100),
       ISNULL((SELECT MAX(x.ItemOrderNo) FROM Erp_BudgetItem x WHERE x.BudgetId = @BudgetId), 0) + ROW_NUMBER() OVER (ORDER BY pr.ProjectCode),
       0, 0, 1, GETDATE(), @UserId, 0, GETDATE(), @UserId
FROM @Pax p
LEFT JOIN Erp_Project pr ON pr.RecId = p.ProjectId
WHERE NOT EXISTS (SELECT 1 FROM Erp_BudgetItem i WHERE i.BudgetId = @BudgetId AND ISNULL(i.IsDeleted, 0) = 0 AND i.Pax IS NOT NULL
                    AND i.AccountId IS NULL AND i.CostCenterId IS NULL AND i.DepartmentId IS NULL AND i.ProjectId = p.ProjectId);");
            return BudgetDb.Execute(sb.ToString(), BudgetDb.Args(
                "CompanyId", BudgetDb.CompanyId,
                "UserId", BudgetDb.UserId,
                "Year", year,
                "Month", month,
                "BudgetType", BudgetManagementConsts.GLAccountBudgetType,
                "Explanation", SLanguage.GetString("Personel Bütçesi")));
        }
    }
}
