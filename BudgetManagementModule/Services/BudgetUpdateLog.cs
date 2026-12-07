using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Açılışta bütçe sürüm güncellemesinin sonucunu Logs\BudgetDbUpdate.log dosyasına yazar.
    /// Live betik hatasını yutar ve Logs\DBUpdateError.log içine bırakır; bu sınıf o kaydı da özetler.
    /// </summary>
    public static class BudgetUpdateLog
    {
        public static string LastPath { get; private set; }

        public static string LastError { get; private set; }

        public static void Write()
        {
            LastError = null;
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("==== " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " bütçe açılış güncellemesi ====");
            try
            {
                sb.AppendLine("Veritabanı: " + BudgetDb.Str(BudgetDb.Scalar("SELECT DB_NAME()")));
                sb.AppendLine("Gömülü güncelleme bloğu: " + EmbeddedUpdateCount());
                DataTable version = BudgetDb.Query("Meta_DBVersion", @"
SELECT MajorNo, MinorNo, ReleaseNo,
       CONVERT(varchar(19), VersionDate, 120) AS VersionDate,
       CONVERT(varchar(19), UpdatedAt, 120) AS UpdatedAt
  FROM Meta_DBVersion WHERE ProgramNo = 3035");
                if (version.Rows.Count == 0)
                    sb.AppendLine("Kayıtlı sürüm: yok");
                else
                {
                    DataRow row = version.Rows[0];
                    sb.AppendLine("Kayıtlı sürüm: " + row["MajorNo"] + "." + row["MinorNo"] + "." + row["ReleaseNo"]
                        + "  tarih=" + row["VersionDate"] + "  yazıldı=" + row["UpdatedAt"]);
                }

                DataTable tables = BudgetDb.Query("Objects", @"
SELECT v.Name, CASE WHEN OBJECT_ID(v.Name, N'U') IS NULL THEN 0 ELSE 1 END AS Var
  FROM (VALUES
        (N'Erp_BudgetMainGroup'),
        (N'Erp_BudgetCoverLine'),
        (N'Erp_BudgetReport'),
        (N'Erp_BudgetReportLine'),
        (N'Erp_BudgetReportSource'),
        (N'Erp_BudgetReportSourceMember')) v(Name)");
                foreach (DataRow row in tables.Rows)
                    sb.AppendLine(row["Name"] + ": " + (Convert.ToInt32(row["Var"]) == 1 ? "var" : "YOK"));

                sb.AppendLine();
                AppendVersionCatalog(sb, version.Rows.Count == 0 ? (int?)null : Convert.ToInt32(version.Rows[0]["ReleaseNo"]));

                string framework = FrameworkErrors();
                if (string.IsNullOrEmpty(framework))
                    sb.AppendLine("Bu açılışta Logs\\DBUpdateError.log dosyasına yeni kayıt düşmedi.");
                else
                {
                    sb.AppendLine("Framework güncelleme hatası:");
                    sb.AppendLine(framework);
                }
            }
            catch (Exception ex)
            {
                sb.AppendLine("Kayıt okunamadı: " + ex.GetType().Name + ": " + ex.Message);
                if (string.IsNullOrEmpty(LastError))
                    LastError = ex.Message;
            }

            try
            {
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Logs");
                Directory.CreateDirectory(dir);
                LastPath = Path.Combine(dir, "BudgetDbUpdate.log");
                File.AppendAllText(LastPath, sb.ToString() + Environment.NewLine, new UTF8Encoding(true));
            }
            catch (Exception ex)
            {
                LastPath = null;
                if (string.IsNullOrEmpty(LastError))
                    LastError = ex.Message;
            }
        }

        public static string DialogSuffix()
        {
            StringBuilder sb = new StringBuilder();
            if (!string.IsNullOrEmpty(LastError))
            {
                string error = LastError;
                if (error.Length > 500)
                    error = error.Substring(0, 500);
                sb.AppendLine();
                sb.Append(error);
            }
            if (!string.IsNullOrEmpty(LastPath))
            {
                sb.AppendLine();
                sb.Append("Ayrıntı: " + LastPath);
            }
            return sb.ToString();
        }

        static readonly Regex CreateTable = new Regex(@"CREATE\s+TABLE\s+\[?(?<t>[A-Za-z_][A-Za-z0-9_]*)\]?", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex AddColumn = new Regex(@"ALTER\s+TABLE\s+\[?(?<t>[A-Za-z_][A-Za-z0-9_]*)\]?\s+ADD\s+(?!CONSTRAINT\b)\[?(?<c>[A-Za-z_][A-Za-z0-9_]*)\]?", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex DropTable = new Regex(@"DROP\s+TABLE\s+(?:\[dbo\]\.)?\[?(?<t>[A-Za-z_][A-Za-z0-9_]*)\]?", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex UpdateTable = new Regex(@"UPDATE\s+\[?(?<t>Erp_[A-Za-z0-9_]+|Meta_[A-Za-z0-9_]+)\]?", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex InsertTable = new Regex(@"INSERT\s+INTO\s+\[?(?<t>Erp_[A-Za-z0-9_]+|Meta_[A-Za-z0-9_]+)\]?", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex ParameterId = new Regex(@"VALUES\s*\(\s*3035\s*,\s*(?<id>\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        static int EmbeddedUpdateCount()
        {
            string xml = LoadScripts();
            if (string.IsNullOrEmpty(xml))
                return 0;
            return Regex.Matches(xml, "<Updates>").Count;
        }

        static string LoadScripts()
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("BudgetManagementModule.BudgetManagementModuleDbUpdateScripts.xml"))
            {
                if (stream == null)
                    return null;
                using (StreamReader reader = new StreamReader(stream))
                    return reader.ReadToEnd();
            }
        }

        static void AppendVersionCatalog(StringBuilder sb, int? release)
        {
            string xml = LoadScripts();
            if (string.IsNullOrEmpty(xml))
            {
                sb.AppendLine("Sürüm betikleri okunamadı.");
                return;
            }

            XDocument doc = XDocument.Parse(xml);
            XElement root = doc.Root;
            if (root == null)
                return;

            sb.AppendLine("Sürüm işlemleri:");
            XElement create = root.Element("CreateScript");
            if (create != null)
            {
                XElement stamp = create.Element("DbVersion");
                XElement body = create.Element("CreateScript");
                string build = stamp == null || stamp.Element("Build") == null ? "?" : stamp.Element("Build").Value.Trim();
                sb.AppendLine("İlk kurulum (damga sürüm " + build + ")");
                AppendOperations(sb, body == null ? string.Empty : body.Value);
            }

            XElement updates = root.Element("Updates");
            if (updates == null)
                return;

            XElement version = null;
            foreach (XElement child in updates.Elements())
            {
                if (child.Name.LocalName == "Version")
                {
                    version = child;
                    continue;
                }
                if (child.Name.LocalName != "Script" || version == null)
                    continue;

                string buildText = version.Element("Build") == null ? "?" : version.Element("Build").Value.Trim();
                int build;
                string state = string.Empty;
                if (int.TryParse(buildText, out build))
                {
                    if (!release.HasValue)
                        state = " — kayıt yok";
                    else if (build <= release.Value)
                        state = " — uygulandı";
                    else
                        state = " — henüz yok";
                }
                sb.AppendLine("Sürüm " + buildText + state);
                AppendOperations(sb, child.Value);
                version = null;
            }
        }

        static void AppendOperations(StringBuilder sb, string sql)
        {
            if (string.IsNullOrEmpty(sql))
            {
                sb.AppendLine("  işlem yok");
                return;
            }

            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int count = 0;
            count += WriteMatches(sb, seen, CreateTable.Matches(sql), delegate (Match m) { return "Tablo " + m.Groups["t"].Value + " oluşturulur"; });
            count += WriteMatches(sb, seen, AddColumn.Matches(sql), delegate (Match m) { return "Alan " + m.Groups["t"].Value + "." + m.Groups["c"].Value + " eklenir"; });
            count += WriteMatches(sb, seen, DropTable.Matches(sql), delegate (Match m) { return "Tablo " + m.Groups["t"].Value + " silinir"; });
            count += WriteMatches(sb, seen, UpdateTable.Matches(sql), delegate (Match m) { return "Kayıt güncellenir: " + m.Groups["t"].Value; });
            count += WriteMatches(sb, seen, InsertTable.Matches(sql), delegate (Match m) { return "Kayıt eklenir: " + m.Groups["t"].Value; });

            List<string> parameters = new List<string>();
            foreach (Match match in ParameterId.Matches(sql))
            {
                string id = match.Groups["id"].Value;
                if (!parameters.Contains(id))
                    parameters.Add(id);
            }
            if (parameters.Count > 0 && seen.Add("param"))
            {
                sb.AppendLine("  Parametre: " + string.Join(", ", parameters.ToArray()));
                count++;
            }

            if (sql.IndexOf("ty.name = N'UdtCode'", StringComparison.Ordinal) >= 0 && seen.Add("udtcode"))
            {
                sb.AppendLine("  Alan tipi: UdtCode -> nvarchar(100)");
                sb.AppendLine("  Alan tipi: UdtName -> nvarchar(1000)");
                sb.AppendLine("  Alan tipi: int kimlik RecId -> bigint (UdtRecId)");
                sb.AppendLine("  Alan tipi: BudgetGroupId ve BudgetReportId -> bigint (UdtRecId)");
                count += 4;
            }

            if (count == 0)
                sb.AppendLine("  işlem yok");
        }

        static int WriteMatches(StringBuilder sb, HashSet<string> seen, MatchCollection matches, Func<Match, string> text)
        {
            int count = 0;
            foreach (Match match in matches)
            {
                string line = text(match);
                if (!seen.Add(line))
                    continue;
                sb.AppendLine("  " + line);
                count++;
            }
            return count;
        }

        static string FrameworkErrors()
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Logs", "DBUpdateError.log");
            if (!File.Exists(path))
                path = Path.Combine(Environment.CurrentDirectory, "Logs", "DBUpdateError.log");
            if (!File.Exists(path))
                return null;
            if (File.GetLastWriteTime(path) < Process.GetCurrentProcess().StartTime.AddSeconds(-5))
                return null;

            string tail = Tail(path, 16000);
            MatchCollection matches = Regex.Matches(tail, @"Error:(?<e>.*?)\r?\nBlock:", RegexOptions.Singleline);
            if (matches.Count == 0)
                return null;
            StringBuilder sb = new StringBuilder();
            int start = Math.Max(0, matches.Count - 3);
            for (int i = start; i < matches.Count; i++)
            {
                string error = matches[i].Groups["e"].Value.Trim();
                if (error.Length > 800)
                    error = error.Substring(0, 800);
                sb.AppendLine(error);
                LastError = error;
            }
            return sb.ToString().TrimEnd();
        }

        static string Tail(string path, int max)
        {
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                int take = (int)Math.Min(stream.Length, max);
                if (take <= 0)
                    return string.Empty;
                stream.Seek(-take, SeekOrigin.End);
                byte[] buffer = new byte[take];
                stream.Read(buffer, 0, take);
                string utf8 = Encoding.UTF8.GetString(buffer);
                if (utf8.IndexOf("Error:", StringComparison.Ordinal) >= 0)
                    return utf8;
                return Encoding.Default.GetString(buffer);
            }
        }
    }
}
