using System;
using System.Collections.Generic;
using System.Data;
using BudgetManagementModule.Common;
using Sentez.Common.Commands;
using Sentez.Common.InformationMessages;
using Sentez.Common.ModuleBase;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Bütçe tipi fiş numarası başlangıç serisi. Grup 3035. PrmId 10 ve 11 gelir ve giderdir.
    /// 12 ve 13 tonaj parametresidir. Sonraki tipler 14'ten sürer. # yıl ve ayın yeridir.
    /// </summary>
    public static class BudgetReceiptSeries
    {
        public const int GroupId = (int)Modules.ExternalModule37;

        public sealed class Row
        {
            public int ParameterId;
            public short BudgetType;
            public string Title;
            public string Series;
        }

        public static readonly Row[] Catalog =
        {
            new Row { ParameterId = 10, BudgetType = 2, Title = "Gelir Bütçe", Series = "GL00#####" },
            new Row { ParameterId = 11, BudgetType = 2, Title = "Gider Bütçe", Series = "GD00####" },
            new Row { ParameterId = 14, BudgetType = 1, Title = "Satış Bütçe", Series = "######" },
            new Row { ParameterId = 15, BudgetType = 5, Title = "Personel Bütçe", Series = "######" },
            new Row { ParameterId = 16, BudgetType = 10, Title = "Döviz Kuru Bütçe", Series = "######" },
            new Row { ParameterId = 17, BudgetType = 20, Title = "Muhasebe Fiili Gelir", Series = "GLR0######" },
            new Row { ParameterId = 18, BudgetType = 20, Title = "Muhasebe Fiili Gider", Series = "GDR1######" },
            new Row { ParameterId = 19, BudgetType = 21, Title = "Satış Fiili", Series = "STN1######" },
            new Row { ParameterId = 20, BudgetType = 30, Title = "Döviz Fiili", Series = "KUR0######" },
            new Row { ParameterId = 21, BudgetType = 33, Title = "Sabit Kıymet Bütçe", Series = "SKB0######" },
            new Row { ParameterId = 22, BudgetType = 33, Title = "Sabit Kıymet Fiili", Series = "SKF0######" },
            new Row { ParameterId = 23, BudgetType = 133, Title = "Sabit Kıymet Önceki Yıl", Series = "SKB0######" },
            new Row { ParameterId = 24, BudgetType = 99, Title = "Diğer", Series = "DG00######" }
        };

        static bool _seeded;

        public static string Shown(int parameterId, string stored, string fallback)
        {
            string value = string.IsNullOrWhiteSpace(stored) ? fallback : stored.Trim();
            if (value.IndexOf('#') >= 0)
                return value;
            if (parameterId == 10 && value.Length == 2)
                return "GL" + value + "#####";
            if (parameterId == 11 && value.Length == 2)
                return "GD" + value + "####";
            return value;
        }

        public static string EnsureDefaults()
        {
            if (_seeded)
                return null;
            foreach (Row row in Catalog)
            {
                string error = BudgetDb.Execute(@"
IF NOT EXISTS (
    SELECT 1 FROM Erp_Parameter WITH (NOLOCK)
    WHERE PrmGroup = @Group AND PrmId = @Id AND CompanyId IS NULL AND WorkplaceId IS NULL AND ISNULL(IsDeleted, 0) = 0)
INSERT INTO Erp_Parameter (PrmGroup, PrmId, CompanyId, WorkplaceId, PrmValue, Explanation, IsDeleted, InsertedAt)
VALUES (@Group, @Id, NULL, NULL, @Value, @Explanation, 0, GETDATE());",
                    BudgetDb.Args("Group", GroupId, "Id", row.ParameterId, "Value", row.Series, "Explanation", row.Title + " fiş no başlangıç serisi"));
                if (!string.IsNullOrEmpty(error))
                    return error;
            }
            _seeded = true;
            return null;
        }

        public static List<Row> Load(int companyId)
        {
            string seedError = EnsureDefaults();
            Dictionary<int, Row> map = new Dictionary<int, Row>();
            foreach (Row row in Catalog)
            {
                map[row.ParameterId] = new Row
                {
                    ParameterId = row.ParameterId,
                    BudgetType = row.BudgetType,
                    Title = row.Title,
                    Series = row.Series
                };
            }
            string readError = null;
            try
            {
                DataTable table = BudgetDb.Query("ReceiptSeries", @"
SELECT PrmId, PrmValue, CompanyId
FROM Erp_Parameter WITH (NOLOCK)
WHERE PrmGroup = @Group AND PrmId IN (10, 11, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24)
  AND WorkplaceId IS NULL AND ISNULL(IsDeleted, 0) = 0
  AND (CompanyId IS NULL OR CompanyId = @Company)",
                    BudgetDb.Args("Group", GroupId, "Company", companyId));
                List<DataRow> rows = new List<DataRow>();
                foreach (DataRow row in table.Rows)
                    rows.Add(row);
                rows.Sort((left, right) => CompanyRank(left).CompareTo(CompanyRank(right)));
                foreach (DataRow row in rows)
                {
                    int id = BudgetDb.Int(row["PrmId"]);
                    if (!map.TryGetValue(id, out Row series))
                        continue;
                    bool companyRow = row["CompanyId"] != DBNull.Value && BudgetDb.Int(row["CompanyId"]) == companyId;
                    if (!companyRow && row["CompanyId"] != DBNull.Value)
                        continue;
                    string value = BudgetDb.Str(row["PrmValue"]).Trim();
                    if (value.Length == 0)
                        continue;
                    series.Series = Shown(id, value, series.Series);
                }
            }
            catch (Exception ex)
            {
                readError = ex.Message;
            }
            Tell(!string.IsNullOrEmpty(seedError) ? seedError : readError);
            List<Row> list = new List<Row>();
            foreach (Row row in Catalog)
                list.Add(map[row.ParameterId]);
            return list;
        }

        static string _told;

        static void Tell(string error)
        {
            if (string.IsNullOrEmpty(error) || error == _told)
                return;
            _told = error;
            SysMng.Instance?.ActWndMng?.ShowMsg(error, ConstantStr.Warning);
        }

        public static string SaveCompany(int companyId, IEnumerable<Row> rows)
        {
            if (companyId <= 0 || rows == null)
                return "Şirket seçili değil.";
            foreach (Row row in rows)
            {
                Row catalog = null;
                foreach (Row item in Catalog)
                {
                    if (item.ParameterId == row.ParameterId)
                        catalog = item;
                }
                if (catalog == null)
                    continue;
                string series = string.IsNullOrWhiteSpace(row.Series) ? catalog.Series : row.Series.Trim();
                string error = BudgetDb.Execute(@"
UPDATE Erp_Parameter
   SET PrmValue = @Value, Explanation = @Explanation, UpdatedAt = GETDATE(), IsDeleted = 0
 WHERE PrmGroup = @Group AND PrmId = @Id AND CompanyId = @Company AND WorkplaceId IS NULL AND ISNULL(IsDeleted, 0) = 0;
IF @@ROWCOUNT = 0
INSERT INTO Erp_Parameter (PrmGroup, PrmId, CompanyId, WorkplaceId, PrmValue, Explanation, IsDeleted, InsertedAt)
VALUES (@Group, @Id, @Company, NULL, @Value, @Explanation, 0, GETDATE());",
                    BudgetDb.Args("Group", GroupId, "Id", row.ParameterId, "Company", companyId, "Value", series, "Explanation", catalog.Title + " fiş no başlangıç serisi"));
                if (!string.IsNullOrEmpty(error))
                    return error;
            }
            return null;
        }

        static int CompanyRank(DataRow row)
        {
            return row["CompanyId"] == DBNull.Value ? 0 : 1;
        }
    }
}
