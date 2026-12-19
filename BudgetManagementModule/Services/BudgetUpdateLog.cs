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
    /// Logs\BudgetDbUpdate.log yalnız bütçe sürümü ilerlediğinde yazılır.
    /// Sürüm aynıysa betik okunmaz. Live betik hatası Logs\DBUpdateError.log içine düşerse o açılış da özetlenir.
    /// </summary>
    public static class BudgetUpdateLog
    {
        const int ProgramNo = 3035;

        public static string LastPath { get; private set; }

        public static string LastError { get; private set; }

        public static void WriteIfVersionChanged()
        {
            LastError = null;
            int? release = null;
            DateTime? updatedAt = null;
            int? previous = ReadStamp();
            try
            {
                DataTable version = BudgetDb.Query("Meta_DBVersion", @"
SELECT TOP 1 ReleaseNo, UpdatedAt FROM Meta_DBVersion WHERE ProgramNo = " + ProgramNo);
                if (version.Rows.Count > 0 && version.Rows[0]["ReleaseNo"] != DBNull.Value)
                {
                    release = Convert.ToInt32(version.Rows[0]["ReleaseNo"]);
                    if (version.Rows[0]["UpdatedAt"] != DBNull.Value)
                        updatedAt = Convert.ToDateTime(version.Rows[0]["UpdatedAt"]);
                }
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                return;
            }

            if (!release.HasValue)
                return;

            string framework = FrameworkErrors();
            bool thisLaunch = updatedAt.HasValue && updatedAt.Value >= Process.GetCurrentProcess().StartTime.AddMinutes(-2);
            if (!previous.HasValue)
            {
                SaveStamp(release.Value);
                if (thisLaunch)
                    WriteAdvance(release.Value - 1, release.Value, framework);
                else if (!string.IsNullOrEmpty(framework))
                    WriteFailure(framework);
                return;
            }
            if (release.Value > previous.Value)
            {
                WriteAdvance(previous.Value, release.Value, framework);
                SaveStamp(release.Value);
                return;
            }
            if (!string.IsNullOrEmpty(framework))
                WriteFailure(framework);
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

        static void WriteAdvance(int fromRelease, int toRelease, string framework)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("==== " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " bütçe sürüm güncellemesi ====");
            sb.AppendLine("Önceki sürüm: " + fromRelease);
            sb.AppendLine("Yeni sürüm: " + toRelease);
            try
            {
                sb.AppendLine("Veritabanı: " + BudgetDb.Str(BudgetDb.Scalar("SELECT DB_NAME()")));
                string xml = LoadScripts();
                AppendVersionCatalog(sb, xml, fromRelease, toRelease);
                if (string.IsNullOrEmpty(framework))
                    sb.AppendLine("Bu güncellemede Logs\\DBUpdateError.log dosyasına yeni kayıt düşmedi.");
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
            AppendLog(sb.ToString());
        }

        static void WriteFailure(string framework)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("==== " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " bütçe sürüm güncellemesi ====");
            sb.AppendLine("Sürüm ilerlemedi.");
            sb.AppendLine("Framework güncelleme hatası:");
            sb.AppendLine(framework);
            LastError = framework;
            AppendLog(sb.ToString());
        }

        static void AppendLog(string text)
        {
            try
            {
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Logs");
                Directory.CreateDirectory(dir);
                LastPath = Path.Combine(dir, "BudgetDbUpdate.log");
                File.AppendAllText(LastPath, text + Environment.NewLine, new UTF8Encoding(true));
            }
            catch (Exception ex)
            {
                LastPath = null;
                if (string.IsNullOrEmpty(LastError))
                    LastError = ex.Message;
            }
        }

        static int? ReadStamp()
        {
            try
            {
                string path = StampPath();
                if (!File.Exists(path))
                    return null;
                int release;
                if (int.TryParse(File.ReadAllText(path).Trim(), out release))
                    return release;
            }
            catch (Exception ex)
            {
                if (string.IsNullOrEmpty(LastError))
                    LastError = "Sürüm damgası okunamadı. " + ex.Message;
            }
            return null;
        }

        static void SaveStamp(int release)
        {
            try
            {
                string path = StampPath();
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, release.ToString(), new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                if (string.IsNullOrEmpty(LastError))
                    LastError = "Sürüm damgası yazılamadı. " + ex.Message;
            }
        }

        static string StampPath()
        {
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Logs", "BudgetDbUpdate.ver");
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

        static void AppendVersionCatalog(StringBuilder sb, string xml, int fromRelease, int toRelease)
        {
            if (string.IsNullOrEmpty(xml))
            {
                sb.AppendLine("Sürüm betikleri okunamadı.");
                return;
            }

            XDocument doc = XDocument.Parse(xml);
            XElement root = doc.Root;
            if (root == null)
                return;

            sb.AppendLine("Uygulanan sürüm işlemleri:");
            if (fromRelease < 1)
            {
                XElement create = root.Element("CreateScript");
                if (create != null)
                {
                    XElement stamp = create.Element("DbVersion");
                    XElement body = create.Element("CreateScript");
                    string build = stamp == null || stamp.Element("Build") == null ? "?" : stamp.Element("Build").Value.Trim();
                    sb.AppendLine("İlk kurulum (damga sürüm " + build + ")");
                    AppendOperations(sb, body == null ? string.Empty : body.Value);
                }
            }

            foreach (XElement updates in root.Elements("Updates"))
            {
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
                    version = null;
                    if (!int.TryParse(buildText, out build))
                        continue;
                    if (build <= fromRelease || build > toRelease)
                        continue;

                    sb.AppendLine("Sürüm " + buildText);
                    AppendOperations(sb, child.Value);
                }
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
