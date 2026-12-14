using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Text;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Kişi sayısı. Kayıt tip 5 fişindedir; hesap satırına dokunmaz.
    /// Proje bazında satırda yalnız ProjectId, departman bazında DepartmentId doludur.
    /// Ay fişi Erp_Budget, kişi Erp_BudgetItem.Pax kolonundadır.
    /// </summary>
    public static class PersonnelBudgetEntryService
    {
        public sealed class Entry
        {
            public int LineId;
            public int[] Pax = new int[12];
        }

        public static DataTable Read(int year, bool byProject)
        {
            string key = byProject ? "i.ProjectId" : "i.DepartmentId";
            string grain = byProject
                ? "AND ISNULL(i.ProjectId, 0) > 0 AND ISNULL(i.DepartmentId, 0) = 0 AND ISNULL(i.AccountId, 0) = 0"
                : "AND ISNULL(i.DepartmentId, 0) > 0 AND ISNULL(i.AccountId, 0) = 0";
            return BudgetDb.Query("PersonnelEntry", @"
SELECT " + key + @" AS LineId, MONTH(b.StartDate) AS Mon, MAX(ISNULL(i.Pax, 0)) AS Pax
FROM Erp_Budget b WITH (NOLOCK)
INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
WHERE b.CompanyId = @C AND b.BudgetType = @T
  AND b.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND b.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(b.IsCancelled, 0) = 0
  AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0
  " + grain + @"
GROUP BY " + key + ", MONTH(b.StartDate)",
                BudgetDb.Args("C", BudgetDb.CompanyId, "Y", year, "T", BudgetManagementConsts.PersonnelBudgetType));
        }

        public static string Save(int year, IList<Entry> rows, bool byProject)
        {
            if (rows == null || rows.Count == 0)
                return null;
            Dictionary<int, int> projects = byProject ? null : DepartmentProjects();
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("DECLARE @Rows TABLE (ProjectId INT, DepartmentId INT, Mon INT, Pax INT, BudgetNo NVARCHAR(25));");
            foreach (Entry entry in rows)
            {
                if (entry == null || entry.LineId <= 0)
                    continue;
                int projectId = entry.LineId;
                int departmentId = 0;
                if (!byProject)
                {
                    departmentId = entry.LineId;
                    projectId = 0;
                    if (projects != null)
                        projects.TryGetValue(departmentId, out projectId);
                }
                int[] pax = entry.Pax ?? new int[12];
                for (int month = 1; month <= 12; month++)
                {
                    int people = Math.Max(0, month - 1 < pax.Length ? pax[month - 1] : 0);
                    sb.AppendLine("INSERT INTO @Rows VALUES ("
                        + projectId.ToString(CultureInfo.InvariantCulture) + ", "
                        + departmentId.ToString(CultureInfo.InvariantCulture) + ", "
                        + month.ToString(CultureInfo.InvariantCulture) + ", "
                        + people.ToString(CultureInfo.InvariantCulture) + ", N'"
                        + BudgetManagementConsts.BudgetNo(year, month) + "');");
                }
            }
            sb.AppendLine(@"
INSERT INTO Erp_Budget (CompanyId, BudgetType, BudgetNo, StartDate, EndDate, Explanation, IsChecked, IsApproved, ApprovedAt, ApprovedBy, IsLocked, IsClosed, IsCancelled, IsDeleted, ControlCode, InsertedAt, InsertedBy)
SELECT @C, @T, m.BudgetNo, DATEFROMPARTS(@Y, m.Mon, 1), EOMONTH(DATEFROMPARTS(@Y, m.Mon, 1)),
       LEFT(N'Personel bütçe kişi - ' + m.BudgetNo, 100), 0, 1, GETDATE(), @U, 0, 0, 0, 0, 0, GETDATE(), @U
FROM (SELECT DISTINCT Mon, BudgetNo FROM @Rows) m
WHERE NOT EXISTS (
    SELECT 1 FROM Erp_Budget b
    WHERE b.CompanyId = @C AND b.BudgetType = @T AND b.BudgetNo = m.BudgetNo AND ISNULL(b.IsDeleted, 0) = 0);

UPDATE i SET Pax = r.Pax, ProjectId = NULLIF(r.ProjectId, 0), DepartmentId = NULLIF(r.DepartmentId, 0), CDType = 1,
       IsApproved = 1, UpdatedAt = GETDATE(), UpdatedBy = @U
FROM Erp_BudgetItem i
INNER JOIN Erp_Budget b ON b.RecId = i.BudgetId
INNER JOIN @Rows r ON r.BudgetNo = b.BudgetNo
  AND ((@Mode = 1 AND ISNULL(i.ProjectId, 0) = r.ProjectId AND ISNULL(i.DepartmentId, 0) = 0)
    OR (@Mode = 2 AND ISNULL(i.DepartmentId, 0) = r.DepartmentId))
WHERE b.CompanyId = @C AND b.BudgetType = @T AND ISNULL(b.IsDeleted, 0) = 0
  AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.AccountId, 0) = 0;

INSERT INTO Erp_BudgetItem (BudgetId, StartDate, EndDate, ProjectId, DepartmentId, Amount, Quantity, UnitPrice, Pax, CDType, Explanation,
                            IsDeleted, IsCancelled, IsApproved, ApprovedAt, ApprovedBy, ControlCode, InsertedAt, InsertedBy)
SELECT b.RecId, b.StartDate, b.EndDate, NULLIF(r.ProjectId, 0), NULLIF(r.DepartmentId, 0), 0, 0, 0, r.Pax, 1, N'Kişi sayısı',
       0, 0, 1, GETDATE(), @U, 0, GETDATE(), @U
FROM @Rows r
INNER JOIN Erp_Budget b ON b.CompanyId = @C AND b.BudgetType = @T AND b.BudgetNo = r.BudgetNo AND ISNULL(b.IsDeleted, 0) = 0
WHERE b.RecId = (
    SELECT MIN(x.RecId) FROM Erp_Budget x
    WHERE x.CompanyId = @C AND x.BudgetType = @T AND x.BudgetNo = r.BudgetNo AND ISNULL(x.IsDeleted, 0) = 0)
  AND NOT EXISTS (
    SELECT 1 FROM Erp_BudgetItem i
    WHERE i.BudgetId = b.RecId AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.AccountId, 0) = 0
      AND ((@Mode = 1 AND ISNULL(i.ProjectId, 0) = r.ProjectId AND ISNULL(i.DepartmentId, 0) = 0)
        OR (@Mode = 2 AND ISNULL(i.DepartmentId, 0) = r.DepartmentId)));");
            return BudgetDb.Execute(sb.ToString(), BudgetDb.Args(
                "C", BudgetDb.CompanyId,
                "U", BudgetDb.UserId,
                "Y", year,
                "T", BudgetManagementConsts.PersonnelBudgetType,
                "Mode", byProject ? 1 : 2));
        }

        static Dictionary<int, int> DepartmentProjects()
        {
            Dictionary<int, int> map = new Dictionary<int, int>();
            foreach (DataRow row in BudgetLookupData.Departments().Rows)
                map[BudgetDb.Int(row["RecId"])] = BudgetDb.Int(row["ProjectId"]);
            return map;
        }
    }
}
