using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Kapak rapor satır başlığı. Kaynak, bütçe tipi Bütçe Kapak olan ana grup kartıdır.
    /// Kod grup kodu, başlık grup adıdır. Yeni satır aynı karta yazılır.
    /// </summary>
    public static class CoverRowTitle
    {
        public sealed class Row
        {
            public long RecId;
            public int WorkplaceId;
            public int Sort;
            public string Code = "";
            public string Title = "";
            public byte Side = BudgetManagementConsts.CDTypeExpense;
            public bool InUse = true;
        }

        public static List<Row> Load(int companyId, out string error)
        {
            error = null;
            List<Row> rows = new List<Row>();
            if (companyId <= 0)
                return rows;
            try
            {
                DataTable table = BudgetDb.QueryLive("CoverTitles", @"
SELECT RecId, ISNULL(WorkplaceId, 0) AS WorkplaceId,
       ISNULL(BudgetGroupCode, N'') AS Code,
       ISNULL(BudgetGroupName, N'') AS Title,
       ISNULL(CDType, 1) AS Side,
       ISNULL(InUse, 1) AS InUse,
       CASE WHEN ISNULL(CDType, 1) = 0 THEN NULLIF(IncomeOrderNo, 0) ELSE NULLIF(ExpenseOrderNo, 0) END AS SortOrder
FROM Erp_BudgetMainGroup WITH (NOLOCK)
WHERE CompanyId = @C AND BudgetType = @T AND ISNULL(IsDeleted, 0) = 0
ORDER BY CASE WHEN ISNULL(CDType, 1) = 0 THEN ISNULL(NULLIF(IncomeOrderNo, 0), 999999) ELSE ISNULL(NULLIF(ExpenseOrderNo, 0), 999999) END,
         BudgetGroupCode",
                    BudgetDb.Args("C", companyId, "T", BudgetManagementConsts.CoverBudgetType));
                foreach (DataRow data in table.Rows)
                    rows.Add(Read(data));
            }
            catch (Exception ex)
            {
                error = "Bütçe kapak kartları okunamadı. " + ex.Message;
            }
            return rows;
        }

        public static string Save(int companyId, int userId, int workplaceId, DataTable table)
        {
            string invalid = Validate(table);
            if (!string.IsNullOrEmpty(invalid))
                return invalid;
            if (table == null)
                return null;
            if (companyId <= 0)
                return "Şirket seçili değil.";

            foreach (DataRow data in table.Rows)
            {
                if (data.RowState != DataRowState.Deleted)
                    continue;
                long id = IdOf(data, DataRowVersion.Original);
                if (id <= 0)
                    continue;
                string error = BudgetDb.Execute(@"
UPDATE Erp_BudgetMainGroup
SET IsDeleted = 1, DeletedAt = GETDATE(), DeletedBy = @User
WHERE RecId = @Id AND CompanyId = @C AND BudgetType = @T AND ISNULL(IsDeleted, 0) = 0",
                    BudgetDb.Args("Id", id, "C", companyId, "T", BudgetManagementConsts.CoverBudgetType, "User", userId));
                if (!string.IsNullOrEmpty(error))
                    return error;
            }

            foreach (Row row in FromTable(table, true))
            {
                int place = row.WorkplaceId > 0 ? row.WorkplaceId : workplaceId;
                string taken = Taken(companyId, place, row.RecId, row.Code);
                if (!string.IsNullOrEmpty(taken))
                    return taken;
                bool income = row.Side == BudgetManagementConsts.CDTypeIncome;
                object incomeOrder = income && row.Sort > 0 ? (object)row.Sort : DBNull.Value;
                object expenseOrder = !income && row.Sort > 0 ? (object)row.Sort : DBNull.Value;
                object placeValue = place > 0 ? (object)place : DBNull.Value;
                string error;
                if (row.RecId > 0)
                {
                    error = BudgetDb.Execute(@"
UPDATE Erp_BudgetMainGroup
SET BudgetGroupCode = @Code, BudgetGroupName = @Name, CDType = @Side, InUse = @Use,
    IncomeOrderNo = @IncomeOrder, ExpenseOrderNo = @ExpenseOrder,
    UpdatedAt = GETDATE(), UpdatedBy = @User
WHERE RecId = @Id AND CompanyId = @C AND BudgetType = @T AND ISNULL(IsDeleted, 0) = 0",
                        BudgetDb.Args(
                            "Id", row.RecId, "C", companyId, "T", BudgetManagementConsts.CoverBudgetType,
                            "Code", row.Code, "Name", row.Title, "Side", row.Side, "Use", row.InUse ? 1 : 0,
                            "IncomeOrder", incomeOrder, "ExpenseOrder", expenseOrder, "User", userId));
                }
                else
                {
                    error = BudgetDb.Execute(@"
INSERT INTO Erp_BudgetMainGroup
    (CompanyId, WorkplaceId, BudgetType, BudgetGroupCode, BudgetGroupName, CDType, InUse,
     IncomeOrderNo, ExpenseOrderNo, IsDeleted, InsertedAt, InsertedBy)
VALUES
    (@C, @Place, @T, @Code, @Name, @Side, @Use, @IncomeOrder, @ExpenseOrder, 0, GETDATE(), @User)",
                        BudgetDb.Args(
                            "C", companyId, "Place", placeValue, "T", BudgetManagementConsts.CoverBudgetType,
                            "Code", row.Code, "Name", row.Title, "Side", row.Side, "Use", row.InUse ? 1 : 0,
                            "IncomeOrder", incomeOrder, "ExpenseOrder", expenseOrder, "User", userId));
                }
                if (!string.IsNullOrEmpty(error))
                    return error;
            }
            return null;
        }

        public static DataTable Table(IList<Row> rows)
        {
            DataTable table = new DataTable();
            table.Columns.Add("RecId", typeof(long));
            table.Columns.Add("WorkplaceId", typeof(int));
            table.Columns.Add("SortOrder", typeof(int));
            table.Columns.Add("Code", typeof(string));
            table.Columns.Add("Title", typeof(string));
            table.Columns.Add("Side", typeof(byte));
            table.Columns.Add("InUse", typeof(bool));
            table.Columns.Add("Page", typeof(string));
            table.Columns["RecId"].DefaultValue = 0L;
            table.Columns["WorkplaceId"].DefaultValue = 0;
            table.Columns["Code"].DefaultValue = "";
            table.Columns["Title"].DefaultValue = "";
            table.Columns["Side"].DefaultValue = BudgetManagementConsts.CDTypeExpense;
            table.Columns["InUse"].DefaultValue = true;
            table.Columns["Page"].DefaultValue = "Gider";
            if (rows != null)
            {
                foreach (Row row in rows)
                {
                    DataRow data = table.NewRow();
                    data["RecId"] = row.RecId;
                    data["WorkplaceId"] = row.WorkplaceId;
                    if (row.Sort > 0)
                        data["SortOrder"] = row.Sort;
                    data["Code"] = row.Code ?? "";
                    data["Title"] = row.Title ?? "";
                    data["Side"] = row.Side;
                    data["InUse"] = row.InUse;
                    data["Page"] = PageOf(row.Code);
                    table.Rows.Add(data);
                }
            }
            table.DefaultView.Sort = "SortOrder, Code";
            table.AcceptChanges();
            return table;
        }

        public static List<Row> FromTable(DataTable table)
        {
            return FromTable(table, false);
        }

        static List<Row> FromTable(DataTable table, bool changedOnly)
        {
            List<Row> rows = new List<Row>();
            if (table == null)
                return rows;
            foreach (DataRow data in table.Rows)
            {
                if (data.RowState == DataRowState.Deleted || data.RowState == DataRowState.Detached)
                    continue;
                if (changedOnly && data.RowState == DataRowState.Unchanged)
                    continue;
                string code = Cell(data, "Code");
                string title = Cell(data, "Title");
                if (code.Length == 0 && title.Length == 0 && IdOf(data, DataRowVersion.Current) <= 0)
                    continue;
                rows.Add(new Row
                {
                    RecId = IdOf(data, DataRowVersion.Current),
                    WorkplaceId = IntOf(Cell(data, "WorkplaceId")),
                    Sort = IntOf(Cell(data, "SortOrder")),
                    Code = code,
                    Title = title,
                    Side = SideOf(data),
                    InUse = Flag(data, "InUse")
                });
            }
            return rows;
        }

        public static string Validate(DataTable table)
        {
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Row row in FromTable(table))
            {
                if (row.Code.Length == 0)
                    return "Bütçe kapak kartında kod boş olamaz.";
                if (row.Title.Length == 0)
                    return "Bütçe kapak kartında satır başlığı boş olamaz: " + row.Code;
                if (row.Sort < 0)
                    return "Bütçe kapak kartında sıra negatif olamaz: " + row.Code;
                if (row.Side != BudgetManagementConsts.CDTypeIncome && row.Side != BudgetManagementConsts.CDTypeExpense)
                    return "Bütçe kapak kartında Gelir / Gider seçin: " + row.Code;
                if (!seen.Add(row.Code))
                    return "Bütçe kapak kartı kodu yinelenemez: " + row.Code;
            }
            return null;
        }

        /// <summary>
        /// Kod kapak kartında yoksa yedek metin döner. Kart kullanımda değilse null döner; satır rapora yazılmaz.
        /// </summary>
        public static string PageOf(string code)
        {
            string key = (code ?? "").Trim();
            if (Numbered(key, "GL") || Numbered(key, "GD"))
                return "Gelir";
            if (string.Equals(key, "TONAJ", StringComparison.OrdinalIgnoreCase) || string.Equals(key, "KUR", StringComparison.OrdinalIgnoreCase))
                return "Baslik";
            return "Gider";
        }

        static bool Numbered(string code, string prefix)
        {
            if (code.Length <= prefix.Length || !code.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return false;
            for (int i = prefix.Length; i < code.Length; i++)
            {
                if (!char.IsDigit(code[i]))
                    return false;
            }
            return true;
        }

        public static string Display(IList<Row> rows, string code, string fallback)
        {
            string key = (code ?? "").Trim();
            if (key.Length == 0 || rows == null)
                return fallback ?? "";
            foreach (Row row in rows)
            {
                if (row == null || !string.Equals((row.Code ?? "").Trim(), key, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!row.InUse)
                    return null;
                string title = (row.Title ?? "").Trim();
                return title.Length == 0 ? (fallback ?? "") : title;
            }
            return fallback ?? "";
        }

        static string Taken(int companyId, int workplaceId, long recId, string code)
        {
            object found = BudgetDb.Scalar(@"
SELECT TOP 1 RecId
FROM Erp_BudgetMainGroup WITH (NOLOCK)
WHERE CompanyId = @C AND BudgetType = @T AND ISNULL(IsDeleted, 0) = 0
  AND BudgetGroupCode = @Code AND RecId <> @Id
  AND ((@W = 0 AND WorkplaceId IS NULL) OR WorkplaceId = @W)",
                BudgetDb.Args("C", companyId, "T", BudgetManagementConsts.CoverBudgetType, "Code", code, "Id", recId, "W", workplaceId));
            if (found == null)
                return null;
            return "Bu kod bu işyerinde bütçe kapak kartı olarak duruyor: " + code;
        }

        static Row Read(DataRow data)
        {
            return new Row
            {
                RecId = IdOf(data, DataRowVersion.Current),
                WorkplaceId = IntOf(Cell(data, "WorkplaceId")),
                Sort = IntOf(Cell(data, "SortOrder")),
                Code = Cell(data, "Code"),
                Title = Cell(data, "Title"),
                Side = SideOf(data),
                InUse = Flag(data, "InUse")
            };
        }

        static string Cell(DataRow row, string column)
        {
            if (row == null || !row.Table.Columns.Contains(column) || row.IsNull(column))
                return "";
            return Convert.ToString(row[column]).Trim();
        }

        static long IdOf(DataRow row, DataRowVersion version)
        {
            if (row == null || !row.HasVersion(version) || !row.Table.Columns.Contains("RecId"))
                return 0;
            object value = row["RecId", version];
            if (value == null || value == DBNull.Value)
                return 0;
            long id;
            if (long.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out id))
                return id;
            return 0;
        }

        static int IntOf(string value)
        {
            int number;
            if (int.TryParse((value ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out number))
                return number;
            if (int.TryParse((value ?? "").Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out number))
                return number;
            return 0;
        }

        static byte SideOf(DataRow row)
        {
            int side = IntOf(Cell(row, "Side"));
            return side == BudgetManagementConsts.CDTypeIncome
                ? BudgetManagementConsts.CDTypeIncome
                : BudgetManagementConsts.CDTypeExpense;
        }

        static bool Flag(DataRow row, string column)
        {
            if (row == null || !row.Table.Columns.Contains(column) || row.IsNull(column))
                return true;
            object value = row[column];
            if (value is bool bit)
                return bit;
            string text = Convert.ToString(value).Trim();
            return text == "1" || string.Equals(text, "true", StringComparison.OrdinalIgnoreCase);
        }
    }
}
