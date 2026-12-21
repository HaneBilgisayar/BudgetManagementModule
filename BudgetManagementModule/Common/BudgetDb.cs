using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Text;
using Sentez.Common.Commands;
using Sentez.Common.SystemServices;
using Sentez.Data.Tools;
using Sentez.Localization;

namespace BudgetManagementModule.Common
{
    public static class BudgetDb
    {
        public static LiveSession Session => SysMng.Instance.getSession();

        public static int CompanyId => Session?.ActiveCompany?.RecId ?? 0;

        public static int UserId => Convert.ToInt32(Session?.ActiveUser?.RecId ?? 0);

        public static DbParameter Param(string name, object value)
        {
            using (DbCommand command = Session._dbInfo.Connection.CreateCommand())
            {
                DbParameter parameter = command.CreateParameter();
                parameter.ParameterName = name.StartsWith("@", StringComparison.Ordinal) ? name : "@" + name;
                parameter.Value = value ?? DBNull.Value;
                return parameter;
            }
        }

        public static DbParameter[] Params(IDictionary<string, object> values)
        {
            List<DbParameter> list = new List<DbParameter>(values == null ? 0 : values.Count);
            if (values != null)
            {
                foreach (KeyValuePair<string, object> item in values)
                    list.Add(Param(item.Key, item.Value));
            }
            return list.ToArray();
        }

        public static DataTable Query(string tableName, string sql, IDictionary<string, object> values = null)
        {
            LiveSession session = Session;
            DataTable table = UtilityFunctions.GetDataTableList(session.dbInfo.DBProvider, session.dbInfo.Connection, null, tableName, "SET NOCOUNT ON;\r\n" + sql, Params(values), 600);
            return table ?? new DataTable(tableName);
        }

        /// <summary>
        /// Oturum bağlantısından bağımsız okur. Kart kaydı oturum açılışındaki görüntüde kalmış olsa da kaydedilmiş satırı getirir.
        /// </summary>
        public static DataTable QueryLive(string tableName, string sql, IDictionary<string, object> values = null)
        {
            LiveSession session = Session;
            DbConnection connection = session.dbInfo.GetNewConnection();
            try
            {
                if (connection.State != ConnectionState.Open)
                    connection.Open();
                DataTable table = UtilityFunctions.GetDataTableList(session.dbInfo.DBProvider, connection, null, tableName, "SET NOCOUNT ON;\r\n" + sql, Params(values), 600);
                return table ?? new DataTable(tableName);
            }
            finally
            {
                if (connection.State != ConnectionState.Closed)
                    connection.Close();
                connection.Dispose();
            }
        }

        public static object Scalar(string sql, IDictionary<string, object> values = null)
        {
            DataTable table = Query("Scalar", sql, values);
            if (table.Rows.Count == 0 || table.Columns.Count == 0)
                return null;
            object value = table.Rows[0][0];
            return value == DBNull.Value ? null : value;
        }

        /// <summary>
        /// Gövde tek transaction içinde çalışır; hata olursa geri alınır ve hata metni döner. Başarıda null döner.
        /// Gövde ara sonuç kümesi (SELECT) üretmemelidir.
        /// </summary>
        public static string Execute(string body, IDictionary<string, object> values = null)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("SET XACT_ABORT ON;");
            sb.AppendLine("DECLARE @__Affected INT = 0;");
            sb.AppendLine("BEGIN TRY");
            sb.AppendLine("BEGIN TRANSACTION;");
            sb.AppendLine(body);
            sb.AppendLine("COMMIT TRANSACTION;");
            sb.AppendLine("SELECT CAST(1 AS INT) AS Ok, CAST(N'' AS NVARCHAR(4000)) AS Msg;");
            sb.AppendLine("END TRY");
            sb.AppendLine("BEGIN CATCH");
            sb.AppendLine("IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;");
            sb.AppendLine("SELECT CAST(0 AS INT) AS Ok, ERROR_MESSAGE() AS Msg;");
            sb.AppendLine("END CATCH");

            try
            {
                LiveSession session = Session;
                DataTable result = UtilityFunctions.GetDataTableList(session.dbInfo.DBProvider, session.dbInfo.Connection, null, "ExecuteResult", "SET NOCOUNT ON;\r\n" + sb, Params(values), 900);
                if (result == null || result.Rows.Count == 0)
                    return SqlFailure();
                if (Convert.ToInt32(result.Rows[0]["Ok"]) == 1)
                {
                    LastSqlError = null;
                    return null;
                }
                LastSqlError = Convert.ToString(result.Rows[0]["Msg"]);
                return LoggedFailure("BudgetDb.Execute", LastSqlError, LastSqlError);
            }
            catch (Exception ex)
            {
                LastSqlError = ex.Message;
                return LoggedFailure("BudgetDb.Execute", SqlFailure(), ex);
            }
        }

        static string LoggedFailure(string screen, string userText, object error)
        {
            try
            {
                string code = error is Exception ex
                    ? BudgetErrorLog.Write(screen, ex)
                    : BudgetErrorLog.Write(screen, Convert.ToString(error));
                return userText + " [" + code + "]";
            }
            catch (Exception logEx)
            {
                return userText + "\r\n" + logEx.Message;
            }
        }

        public static string LastSqlError { get; private set; }

        static string SqlFailure()
        {
            string detail = LastSqlError;
            string head = SLanguage.GetString("Veritabanı işlemi tamamlanamadı.");
            return string.IsNullOrWhiteSpace(detail) ? head : head + "\r\n" + detail;
        }

        public static decimal Dec(object value)
        {
            if (value == null || value == DBNull.Value)
                return 0m;
            return Convert.ToDecimal(value);
        }

        public static int Int(object value)
        {
            if (value == null || value == DBNull.Value)
                return 0;
            return Convert.ToInt32(value);
        }

        public static string Str(object value)
        {
            if (value == null || value == DBNull.Value)
                return string.Empty;
            return Convert.ToString(value);
        }

        public static object DbValue(int value)
        {
            return value > 0 ? (object)value : DBNull.Value;
        }

        public static Dictionary<string, object> Args(string name1, object value1)
        {
            Dictionary<string, object> values = new Dictionary<string, object>(1);
            values[name1] = value1;
            return values;
        }

        public static Dictionary<string, object> Args(string name1, object value1, string name2, object value2)
        {
            Dictionary<string, object> values = new Dictionary<string, object>(2);
            values[name1] = value1;
            values[name2] = value2;
            return values;
        }

        public static Dictionary<string, object> Args(string name1, object value1, string name2, object value2, string name3, object value3)
        {
            Dictionary<string, object> values = new Dictionary<string, object>(3);
            values[name1] = value1;
            values[name2] = value2;
            values[name3] = value3;
            return values;
        }

        public static Dictionary<string, object> Args(string name1, object value1, string name2, object value2, string name3, object value3, string name4, object value4)
        {
            Dictionary<string, object> values = new Dictionary<string, object>(4);
            values[name1] = value1;
            values[name2] = value2;
            values[name3] = value3;
            values[name4] = value4;
            return values;
        }

        public static Dictionary<string, object> Args(params object[] pairs)
        {
            int count = pairs == null ? 0 : pairs.Length / 2;
            Dictionary<string, object> values = new Dictionary<string, object>(count);
            if (pairs == null)
                return values;
            for (int i = 0; i + 1 < pairs.Length; i += 2)
                values[Convert.ToString(pairs[i])] = pairs[i + 1];
            return values;
        }
    }
}
