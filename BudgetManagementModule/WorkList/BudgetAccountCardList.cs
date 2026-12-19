using System;
using System.Globalization;
using System.Windows.Input;
using Prism.Ioc;
using Reeb.SqlOM;
using Sentez.Common.Commands;
using Sentez.Common.ModuleBase;
using Sentez.Common.PresentationModels;
using Sentez.Common.Report;
using Sentez.Common.SqlBuilder;
using Sentez.Data.BusinessObjects;
using Sentez.Data.MetaData;
using Sentez.Localization;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.WorkList
{
    /// <summary>
    /// Sabit Tanımlamalar çalışma listesi: bütçe grubu atanmış hesap kartı ve bütçe etiketi.
    /// </summary>
    public abstract class BudgetAccountCardList : ReportBase
    {
        const string Alias = "BudgetAccountCard";

        protected abstract string AccountWhere { get; }

        /// <summary>Doğruysa yalnızca bütçe grubu atanmış kartlar gelir.</summary>
        protected virtual bool RequireBudgetGroup => true;

        protected virtual string TagCodeCaption => SLanguage.GetString("Etiket Kodu");

        protected virtual string TagNameCaption => SLanguage.GetString("Etiket Adı");

        /// <summary>Çalışma yılı yerel borç, alacak, bakiye ve bakiye tipi. Alt hesaplar üst koda yansır.</summary>
        protected virtual bool IncludeBalance => false;

        public override bool CacheResults => false;

        protected BudgetAccountCardList(IContainerExtension container, string name, string title)
            : base(container)
        {
            Name = name;
            Title = SLanguage.GetString(title);
            WorkMode = ReportWorkMode.WorkList;
        }

        public override void Init()
        {
            InitBegin();

            int companyId = activeSession?.ActiveCompany?.RecId ?? BudgetDb.CompanyId;
            bool tag = HasTagColumn();
            string tagCode = tag ? "ISNULL(v.CodeValue, N'')" : "CAST(N'' AS nvarchar(50))";
            string tagName = tag ? "ISNULL(v.Explanation, N'')" : "CAST(N'' AS nvarchar(250))";
            string tagJoin = tag
                ? "\r\nLEFT OUTER JOIN Meta_DataFieldValue v WITH (NOLOCK) ON a.UD_ButceEtiket = v.RecId"
                : string.Empty;

            string accountCode = SLanguage.GetString("Hesap Kodu");
            string accountName = SLanguage.GetString("Hesap Adı");
            string groupCode = SLanguage.GetString("Bütçe Grup Kodu");
            string groupName = SLanguage.GetString("Bütçe Grup Adı");
            string tagCodeCaption = TagCodeCaption;
            string tagNameCaption = TagNameCaption;
            string groupJoin = (RequireBudgetGroup ? "INNER JOIN" : "LEFT JOIN")
                + " Erp_BudgetMainGroup g WITH (NOLOCK) ON a.BudgetGroupId = g.RecId AND ISNULL(g.IsDeleted, 0) = 0";
            string debitCaption = SLanguage.GetString("Borç");
            string creditCaption = SLanguage.GetString("Alacak");
            string balanceCaption = SLanguage.GetString("Bakiye");
            string balanceTypeCaption = SLanguage.GetString("Bakiye Tipi");
            string balanceSelect = string.Empty;
            string balanceJoin = string.Empty;
            if (IncludeBalance)
            {
                int year = CompanyYear(companyId);
                string debitType = SqlText(debitCaption);
                string creditType = SqlText(creditCaption);
                balanceSelect = @",
       ISNULL(bal.Debit, 0) AS " + Quote(debitCaption) + @",
       ISNULL(bal.Credit, 0) AS " + Quote(creditCaption) + @",
       ABS(ISNULL(bal.Debit, 0) - ISNULL(bal.Credit, 0)) AS " + Quote(balanceCaption) + @",
       CASE
         WHEN ISNULL(bal.Debit, 0) > ISNULL(bal.Credit, 0) THEN " + debitType + @"
         WHEN ISNULL(bal.Credit, 0) > ISNULL(bal.Debit, 0) THEN " + creditType + @"
         ELSE N''
       END AS " + Quote(balanceTypeCaption);
                balanceJoin = BalanceJoin(companyId, year);
            }

            string sql = @"
SELECT a.RecId AS RecId,
       a.AccountCode AS " + Quote(accountCode) + @",
       a.AccountName AS " + Quote(accountName) + @",
       ISNULL(g.BudgetGroupCode, N'') AS " + Quote(groupCode) + @",
       ISNULL(g.BudgetGroupName, N'') AS " + Quote(groupName) + @",
       " + tagCode + @" AS " + Quote(tagCodeCaption) + @",
       " + tagName + @" AS " + Quote(tagNameCaption) + balanceSelect + @"
FROM Erp_GLAccount a WITH (NOLOCK)
" + groupJoin + tagJoin + balanceJoin + @"
WHERE a.CompanyId = " + companyId.ToString(CultureInfo.InvariantCulture) + @"
  AND ISNULL(a.IsDeleted, 0) = 0" + AccountWhere + @"
ORDER BY a.AccountCode";

            Statement statement = new Statement(Alias);
            statement.UseSchema = false;
            statement.UseSqlOm = false;
            statement.AddTable(Alias, Alias);
            statement.LoadAllFields(false);
            statement.AddSql(sql);
            statement.SetBaseTable(Alias);
            statement.SetViewTable(Alias);

            statement.AddCol("RecId", Alias, "RecId", false);
            AddText(statement, "AccountCode", accountCode, FieldUsage.Code);
            AddText(statement, "AccountName", accountName, FieldUsage.Name);
            AddText(statement, "BudgetGroupCode", groupCode, FieldUsage.Code);
            AddText(statement, "BudgetGroupName", groupName, FieldUsage.Name);
            AddText(statement, "TagCode", tagCodeCaption, FieldUsage.Code);
            AddText(statement, "TagName", tagNameCaption, FieldUsage.Name);
            if (IncludeBalance)
            {
                AddAmount(statement, "Debit", debitCaption);
                AddAmount(statement, "Credit", creditCaption);
                AddAmount(statement, "Balance", balanceCaption);
                AddText(statement, "BalanceType", balanceTypeCaption, FieldUsage.Name);
            }

            AddStatement(statement);
            InitEnd();
        }

        public override object GetResultFieldValue(int row)
        {
            if (!Data.Tables[0].Columns.Contains(GetResultFieldName()))
                return null;
            return Data.Tables[0].DefaultView[row][GetResultFieldName()];
        }

        public override MenuItemPM GetCommands()
        {
            if (WorkMode == ReportWorkMode.ChoseList || WorkMode == ReportWorkMode.TransferList)
                return base.GetCommands();

            RootMenu = new MenuItemPM();

            short module = (short)Modules.GLModule;
            PmParam openPm = new PmParam("GLAccountPM", "BOCardContext");
            openPm.Name = "GLAccountPM";
            BoParam openBo = new BoParam();
            openBo.ValRefs["ActiveRecordId"] = GetActiveRefId;
            openBo.LogicalModuleId = module;

            OpenCmd = new MenuItemPM("Değiştir", "CmdGeneralOpen");
            OpenCmd.MenuItemCommandParam = new SysCommandParam("GLAccount", "GLAccountPM", openPm, "GLAccountBO", openBo, SLanguage.GetString("Hesap Kartı"), "RecId")
            {
                logicalModuleID = module,
                moduleID = module,
                secID = 1,
                subsecID = 0
            };
            OpenCmd.ShortcutKey = Key.F4;
            OpenCmd.ShortcutKeyModifier = ModifierKeys.Shift;
            RootMenu.Children.Add(OpenCmd);
            return RootMenu;
        }

        static void AddText(Statement statement, string field, string caption, FieldUsage usage)
        {
            statement.AddCol(field, Alias, caption, "", SqlAggregationFunction.None, true, false, usage);
        }

        static void AddAmount(Statement statement, string field, string caption)
        {
            statement.AddCol(field, Alias, caption, 0, SqlAggregationFunction.None, true, false, FieldUsage.Amount);
        }

        /// <summary>
        /// Yerel para toplamı. Döviz satırları (ForexId dolu) muhasebe kart listesindeki borç ve alacağa girmez.
        /// Alt hesap tutarı, kodu kendisiyle başlayan üst hesaba eklenir.
        /// </summary>
        static string BalanceJoin(int companyId, int year)
        {
            string id = companyId.ToString(CultureInfo.InvariantCulture);
            string fiscal = year.ToString(CultureInfo.InvariantCulture);
            return @"
LEFT JOIN (
    SELECT p.RecId,
           SUM(ISNULL(s.Debit, 0)) AS Debit,
           SUM(ISNULL(s.Credit, 0)) AS Credit
    FROM Erp_GLAccount p WITH (NOLOCK)
    LEFT JOIN (
        SELECT RTRIM(a.AccountCode) AS AccountCode,
               SUM(" + MonthSum("Debit") + @") AS Debit,
               SUM(" + MonthSum("Credit") + @") AS Credit
        FROM Erp_GLAccount a WITH (NOLOCK)
        INNER JOIN Erp_GLAccountTotal t WITH (NOLOCK) ON t.AccountId = a.RecId AND t.FiscalYear = " + fiscal + @" AND t.ForexId IS NULL
        WHERE a.CompanyId = " + id + @" AND ISNULL(a.IsDeleted, 0) = 0
        GROUP BY RTRIM(a.AccountCode)
    ) s ON s.AccountCode LIKE RTRIM(p.AccountCode) + N'%'
    WHERE p.CompanyId = " + id + @" AND ISNULL(p.IsDeleted, 0) = 0
    GROUP BY p.RecId
) bal ON bal.RecId = a.RecId";
        }

        static string MonthSum(string prefix)
        {
            string[] parts = new string[12];
            for (int month = 1; month <= 12; month++)
                parts[month - 1] = "ISNULL(t." + prefix + month.ToString("00", CultureInfo.InvariantCulture) + ", 0)";
            return string.Join(" + ", parts);
        }

        static int CompanyYear(int companyId)
        {
            try
            {
                object value = BudgetDb.Scalar(
                    "SELECT YEAR(StartDate) FROM Erp_Company WITH (NOLOCK) WHERE RecId = @C",
                    BudgetDb.Args("C", companyId));
                if (value != null && int.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out int year) && year >= 2000 && year <= 2100)
                    return year;
            }
            catch (Exception)
            {
                // Şirket başlangıç yılı okunamazsa liste, takvim yılını kullanır.
            }
            return DateTime.Today.Year;
        }

        static string SqlText(string value)
        {
            return BudgetSql.Literal(value);
        }

        static string Quote(string caption)
        {
            return "[" + (caption ?? string.Empty).Replace("]", "]]") + "]";
        }

        static bool HasTagColumn()
        {
            try
            {
                object value = BudgetDb.Scalar("SELECT COL_LENGTH(N'Erp_GLAccount', N'UD_ButceEtiket')");
                return value != null && value != System.DBNull.Value;
            }
            catch (System.Exception)
            {
                return false;
            }
        }
    }
}
