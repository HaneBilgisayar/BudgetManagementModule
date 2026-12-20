using System;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>Cari sözleşme durumunu rapor dönemine göre dört etikete çevirir. Kartta yazılı durum varsa o kullanılır. Dönemsel raporda bitiş tarihi dönemden önceyse durum Sözleşmesi Sona Eren olur.</summary>
    public static class AccountReportStatus
    {
        public const int All = 0;
        public const int Open = 1;
        public const int Ending = 2;
        public const int Ended = 3;
        public const int None = 4;

        public const string Caption = "Sözleşme durumu";
        public const string OpenText = "Sözleşmesi Devam Eden";
        public const string EndingText = "Bu Dönem Aralığında Biten";
        public const string EndedText = "Sözleşmesi Sona Eren";
        public const string NoneText = "Sözleşmesiz";

        public static readonly string[] Choices = { OpenText, EndingText, EndedText, NoneText };

        static bool _columnReady;

        public static string Of(DateTime? start, DateTime? end, int year, int[] window)
        {
            if (start == null && end == null)
                return NoneText;
            if (end == null)
                return OpenText;
            int first = 1;
            int last = 12;
            if (window != null && window.Length > 0)
            {
                first = window[0];
                last = window[window.Length - 1];
            }
            if (first < 1)
                first = 1;
            if (last > 12)
                last = 12;
            if (year < 2000)
                year = 2000;
            DateTime periodStart = new DateTime(year, first, 1);
            DateTime periodEnd = new DateTime(year, last, DateTime.DaysInMonth(year, last));
            DateTime closed = end.Value.Date;
            if (closed < periodStart)
                return EndedText;
            if (closed <= periodEnd)
                return EndingText;
            return OpenText;
        }

        public static string Resolve(int stored, DateTime? start, DateTime? end, int year, int[] window)
        {
            return Resolve(stored, start, end, year, window, null, false);
        }

        public static string Resolve(int stored, DateTime? start, DateTime? end, int year, int[] window, int[] periodMonths, bool seasonal)
        {
            if (seasonal && ClosedBeforePeriod(end, year, periodMonths, window))
                return EndedText;
            string text = Text(stored);
            if (text.Length > 0)
                return text;
            return Of(start, end, year, window);
        }

        static bool ClosedBeforePeriod(DateTime? end, int year, int[] periodMonths, int[] window)
        {
            if (end == null)
                return false;
            int first = FirstMonth(periodMonths);
            if (first == 0)
                first = FirstMonth(window);
            if (first == 0)
                first = 1;
            if (year < 2000)
                year = 2000;
            return end.Value.Date < new DateTime(year, first, 1);
        }

        static int FirstMonth(int[] months)
        {
            if (months == null)
                return 0;
            int first = 0;
            foreach (int month in months)
            {
                if (month < 1 || month > 12)
                    continue;
                if (first == 0 || month < first)
                    first = month;
            }
            return first;
        }

        public static string Text(int code)
        {
            if (code == Open)
                return OpenText;
            if (code == Ending)
                return EndingText;
            if (code == Ended)
                return EndedText;
            if (code == None)
                return NoneText;
            return "";
        }

        public static int Code(string status)
        {
            if (string.Equals(status, OpenText, StringComparison.Ordinal))
                return Open;
            if (string.Equals(status, EndingText, StringComparison.Ordinal))
                return Ending;
            if (string.Equals(status, EndedText, StringComparison.Ordinal))
                return Ended;
            if (string.Equals(status, NoneText, StringComparison.Ordinal))
                return None;
            return All;
        }

        public static bool Keep(string status, int selected)
        {
            return selected <= All || Code(status) == selected;
        }

        public static bool CanEdit(string accountCode)
        {
            string code = (accountCode ?? "").Trim();
            return code.Length > 0
                && !string.Equals(code, "(yok)", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(code, "Carisiz", StringComparison.OrdinalIgnoreCase);
        }

        public static string SelectSql(string alias)
        {
            return HasColumn()
                ? "MAX(" + alias + ".ContractStatus) ContractStatus"
                : "CAST(NULL AS tinyint) ContractStatus";
        }

        public static string Save(int companyId, string accountCode, string status)
        {
            int code = Code(status);
            string account = (accountCode ?? "").Trim();
            if (companyId <= 0 || !CanEdit(account) || code <= All)
                return "Sözleşme durumu yazılamadı.";
            string ready = EnsureColumn();
            if (ready != null)
                return ready;
            return BudgetDb.Execute(@"
UPDATE Erp_CurrentAccount
SET ContractStatus = @S
WHERE CurrentAccountCode = @A
  AND ISNULL(IsDeleted, 0) = 0
  AND (CompanyId = @C OR ISNULL(CompanyId, 0) = 0);
IF @@ROWCOUNT = 0
    RAISERROR(N'Sözleşme durumu cari karta yazılamadı.', 16, 1);",
                BudgetDb.Args("S", code, "C", companyId, "A", account));
        }

        static bool HasColumn()
        {
            if (_columnReady)
                return true;
            object value = BudgetDb.Scalar("SELECT COL_LENGTH(N'Erp_CurrentAccount', N'ContractStatus')");
            bool found = value != null && value != DBNull.Value;
            if (found)
                _columnReady = true;
            return found;
        }

        public static string EnsureReady()
        {
            return EnsureColumn();
        }

        static string EnsureColumn()
        {
            if (HasColumn())
                return null;
            string error = BudgetDb.Execute(@"
IF COL_LENGTH(N'Erp_CurrentAccount', N'ContractStatus') IS NULL
ALTER TABLE [Erp_CurrentAccount] ADD [ContractStatus] [dbo].[UdtInt8] NULL;");
            if (error != null)
                return error;
            _columnReady = true;
            return null;
        }
    }
}
