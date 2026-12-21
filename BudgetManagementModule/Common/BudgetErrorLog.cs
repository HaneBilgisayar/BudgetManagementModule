using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace BudgetManagementModule.Common
{
    /// <summary>Modül hatalarını tarih, kullanıcı, şirket, ekran ve yığın iziyle dosyaya yazar.</summary>
    public static class BudgetErrorLog
    {
        static readonly object Gate = new object();

        public static string Write(string screen, Exception error)
        {
            return Write(screen, error == null ? string.Empty : error.ToString());
        }

        /// <summary>
        /// Yedek yollar için günlük yazar. Yazılamazsa false döner; çağıranın yedek davranışı kesilmez.
        /// </summary>
        public static bool TryWrite(string screen, Exception error)
        {
            try
            {
                Write(screen, error);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static string Write(string screen, string message)
        {
            string code = DateTime.Now.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            try
            {
                string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Logs");
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, "BudgetError.Log");
                StringBuilder line = new StringBuilder();
                line.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
                line.Append(" | ").Append(code);
                line.Append(" | user=").Append(UserIdOrZero());
                line.Append(" | company=").Append(CompanyIdOrZero());
                line.Append(" | screen=").Append(screen ?? string.Empty);
                line.Append(" | ").Append((message ?? string.Empty).Replace("\r\n", " | "));
                line.AppendLine();
                lock (Gate)
                    File.AppendAllText(path, line.ToString(), Encoding.UTF8);
                return code;
            }
            catch (Exception ex)
            {
                throw new IOException("Hata günlüğü yazılamadı. " + ex.Message, ex);
            }
        }

        /// <summary>
        /// Günlük kimlik yedek politikası: oturum okunamazsa 0 yazılır.
        /// Asıl hata metni yine dosyaya gider; günlük yazımı kimlik yüzünden kesilmez.
        /// </summary>
        static int UserIdOrZero()
        {
            try { return BudgetDb.UserId; }
            catch { return 0; }
        }

        /// <summary>Günlük kimlik yedek politikası: şirket okunamazsa 0 yazılır.</summary>
        static int CompanyIdOrZero()
        {
            try { return BudgetDb.CompanyId; }
            catch { return 0; }
        }
    }
}
