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

        /// <summary>
        /// Önizlenen proje satırlarının fiili kişi sayısını yılın fiili kümesine yazar.
        /// Başlık Erp_BudgetActual, satır Erp_BudgetActualItem (tür 7, Pax). Bütçe tablosuna yazılmaz.
        /// </summary>
        public static string Transfer(int year, int month, IEnumerable<StaffTransferLine> lines)
        {
            List<StaffTransferLine> valid = lines.Where(l => l != null && l.ProjectId > 0).ToList();
            if (valid.Count == 0)
                return SLanguage.GetString("Aktarılacak proje satırı yok.");

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("DECLARE @Id BIGINT;");
            sb.AppendLine("DECLARE @Pax TABLE (ProjectId INT, Pax INT);");
            foreach (StaffTransferLine line in valid)
                sb.AppendLine("INSERT INTO @Pax VALUES ("
                    + line.ProjectId.ToString(CultureInfo.InvariantCulture) + ", "
                    + line.ActualPax.ToString(CultureInfo.InvariantCulture) + ");");
            sb.AppendLine(@"
SELECT @Id = RecId FROM Erp_BudgetActual
 WHERE CompanyId = @CompanyId AND FiscalYear = @Year AND ISNULL(IsDeleted, 0) = 0 AND ISNULL(IsApproved, 0) = 1;

IF @Id IS NULL
BEGIN
    INSERT INTO Erp_BudgetActual
        (CompanyId, BudgetNo, FiscalYear, StartDate, EndDate, Explanation, SpecialCode,
         IsApproved, ApprovedAt, ApprovedBy, IsDeleted, InsertedAt, InsertedBy)
    VALUES
        (@CompanyId, N'LIVE-' + CONVERT(NVARCHAR(4), @Year), @Year,
         DATEFROMPARTS(@Year, 1, 1), DATEFROMPARTS(@Year, 12, 31),
         N'Canlı fiili', N'Live', 1, GETDATE(), @UserId, 0, GETDATE(), @UserId);
    SET @Id = SCOPE_IDENTITY();
END

UPDATE i
   SET Pax = p.Pax,
       ProjectCode = LEFT(LTRIM(RTRIM(ISNULL(pr.ProjectCode, N''))), 100),
       StartDate = DATEFROMPARTS(@Year, @Month, 1),
       EndDate = EOMONTH(DATEFROMPARTS(@Year, @Month, 1)),
       CDType = 1,
       Explanation = N'Fiili kişi',
       IsApproved = 1,
       IsDeleted = 0,
       DeletedAt = NULL,
       DeletedBy = NULL,
       UpdatedAt = GETDATE(),
       UpdatedBy = @UserId
  FROM Erp_BudgetActualItem i
 INNER JOIN @Pax p ON p.ProjectId = i.ProjectId
  LEFT JOIN Erp_Project pr ON pr.RecId = p.ProjectId
 WHERE i.BudgetActualId = @Id AND i.CompanyId = @CompanyId
   AND i.ItemType = " + BudgetManagementConsts.ActualItemPersonnel + @" AND i.FiscalMonth = @Month;

INSERT INTO Erp_BudgetActualItem
    (CompanyId, BudgetActualId, ItemOrderNo, ItemType, FiscalMonth, StartDate, EndDate, CDType,
     ProjectId, ProjectCode, Pax, Explanation, IsApproved, IsDeleted, InsertedAt, InsertedBy)
SELECT @CompanyId, @Id,
       ROW_NUMBER() OVER (ORDER BY pr.ProjectCode, p.ProjectId),
       " + BudgetManagementConsts.ActualItemPersonnel + @", @Month,
       DATEFROMPARTS(@Year, @Month, 1), EOMONTH(DATEFROMPARTS(@Year, @Month, 1)), 1,
       p.ProjectId, LEFT(LTRIM(RTRIM(ISNULL(pr.ProjectCode, N''))), 100), p.Pax, N'Fiili kişi',
       1, 0, GETDATE(), @UserId
  FROM @Pax p
  LEFT JOIN Erp_Project pr ON pr.RecId = p.ProjectId
 WHERE NOT EXISTS (
    SELECT 1 FROM Erp_BudgetActualItem i
     WHERE i.BudgetActualId = @Id AND i.ItemType = " + BudgetManagementConsts.ActualItemPersonnel + @"
       AND i.FiscalMonth = @Month AND i.ProjectId = p.ProjectId);");
            return BudgetDb.Execute(sb.ToString(), BudgetDb.Args(
                "CompanyId", BudgetDb.CompanyId,
                "UserId", BudgetDb.UserId,
                "Year", year,
                "Month", month));
        }
    }
}
