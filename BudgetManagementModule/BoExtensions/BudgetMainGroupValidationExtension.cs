using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Text;
using BudgetManagementModule.Common;
using Sentez.Data.BusinessObjects;
using Sentez.Data.Tools;
using Sentez.Localization;

namespace BudgetManagementModule.BoExtensions
{
    public class BudgetMainGroupValidationExtension : BoExtensionBase
    {
        const string IncomeOrder = "IncomeOrderNo";
        const string ExpenseOrder = "ExpenseOrderNo";

        public BudgetMainGroupValidationExtension(BusinessObjectBase bo)
            : base(bo)
        {
        }

        protected override void OnBeforePost(object sender, CancelEventArgs e)
        {
            base.OnBeforePost(sender, e);
            if (e.Cancel || BusinessObject?.Data == null || !BusinessObject.Data.Tables.Contains("Erp_BudgetMainGroup"))
                return;

            DataTable table = BusinessObject.Data.Tables["Erp_BudgetMainGroup"];
            foreach (DataRow row in table.Rows)
            {
                if (row.RowState == DataRowState.Deleted || row.RowState == DataRowState.Unchanged || row.RowState == DataRowState.Detached)
                    continue;
                if (IsDeleted(row))
                    continue;

                string message = null;
                if (row.IsNull("BudgetGroupCode") || string.IsNullOrWhiteSpace(row["BudgetGroupCode"].ToString())
                    || row.IsNull("BudgetGroupName") || string.IsNullOrWhiteSpace(row["BudgetGroupName"].ToString()))
                    message = SLanguage.GetString("Grup kodu/adı boş kayıt yapılamaz.");
                else if (row.IsNull("BudgetType"))
                    message = SLanguage.GetString("Bütçe tipi seçin.");
                else if (row.IsNull("CDType"))
                    message = SLanguage.GetString("Gelir / Gider seçin.");
                else
                {
                    KeepSideOrder(row);
                    if (IsNegative(row, IncomeOrder) || IsNegative(row, ExpenseOrder))
                        message = SLanguage.GetString("Sıra no negatif olamaz.");
                }

                if (message != null)
                {
                    BusinessObject.ErrorMessage = message;
                    e.Cancel = true;
                    return;
                }

                if (row.IsNull("CompanyId") && BusinessObject.ActiveSession?.ActiveCompany?.RecId != null)
                    row["CompanyId"] = BusinessObject.ActiveSession.ActiveCompany.RecId.Value;
            }

            ShiftOrders(table);
        }

        /// <summary>
        /// Yeni ya da değişen sıra no, kendisi dahil sonraki kayıtları bir ileri alır. Kaydedilen kart kendi numarasını korur.
        /// </summary>
        void ShiftOrders(DataTable table)
        {
            List<OrderMove> moves = new List<OrderMove>();
            foreach (DataRow row in table.Rows)
            {
                if (row.RowState != DataRowState.Added && row.RowState != DataRowState.Modified)
                    continue;
                if (IsDeleted(row))
                    continue;
                Collect(row, IncomeOrder, moves);
                Collect(row, ExpenseOrder, moves);
            }

            ShiftColumn(table, moves, IncomeOrder);
            ShiftColumn(table, moves, ExpenseOrder);
        }

        void ShiftColumn(DataTable table, List<OrderMove> moves, string column)
        {
            List<OrderMove> columnMoves = new List<OrderMove>();
            HashSet<DataRow> owners = new HashSet<DataRow>();
            foreach (OrderMove move in moves)
            {
                if (move.Column != column)
                    continue;
                columnMoves.Add(move);
                owners.Add(move.Row);
            }
            if (columnMoves.Count == 0)
                return;

            columnMoves.Sort(delegate(OrderMove left, OrderMove right) { return right.OrderNo.CompareTo(left.OrderNo); });
            List<int> loaded = LoadedIds(table);
            foreach (OrderMove move in columnMoves)
            {
                foreach (DataRow row in table.Rows)
                {
                    if (row.RowState == DataRowState.Deleted || row.RowState == DataRowState.Detached || owners.Contains(row) || IsDeleted(row))
                        continue;
                    int current = OrderOf(row, column, DataRowVersion.Current);
                    if (current >= move.OrderNo)
                        row[column] = current + 1;
                }
                ShiftStored(column, move.OrderNo, RowCompanyId(move.Row), loaded);
            }
        }

        static void Collect(DataRow row, string column, List<OrderMove> moves)
        {
            if (!row.Table.Columns.Contains(column))
                return;
            int orderNo = OrderOf(row, column, DataRowVersion.Current);
            if (orderNo <= 0)
                return;
            int previous = row.RowState == DataRowState.Added ? 0 : OrderOf(row, column, DataRowVersion.Original);
            if (previous == orderNo)
                return;
            moves.Add(new OrderMove(row, column, orderNo));
        }

        static List<int> LoadedIds(DataTable table)
        {
            List<int> loaded = new List<int>();
            foreach (DataRow row in table.Rows)
            {
                if (row.RowState == DataRowState.Deleted || row.RowState == DataRowState.Detached || row.RowState == DataRowState.Added)
                    continue;
                int recId = BudgetDb.Int(row["RecId"]);
                if (recId > 0)
                    loaded.Add(recId);
            }
            return loaded;
        }

        void ShiftStored(string column, int orderNo, int companyId, List<int> loaded)
        {
            if (companyId <= 0 || orderNo <= 0 || BusinessObject.Connection == null)
                return;

            StringBuilder sql = new StringBuilder();
            sql.Append("UPDATE Erp_BudgetMainGroup SET ").Append(column).Append(" = ").Append(column).Append(" + 1");
            sql.Append(" WHERE CompanyId = @CompanyId AND ISNULL(IsDeleted, 0) = 0 AND ISNULL(").Append(column).Append(", 0) >= @OrderNo");
            if (loaded.Count > 0)
                sql.Append(" AND RecId NOT IN (").Append(string.Join(",", loaded)).Append(")");

            UtilityFunctions.SqlCustomNonQuery(
                BusinessObject.Connection,
                BusinessObject.Transaction,
                sql.ToString(),
                BudgetDb.Params(BudgetDb.Args("CompanyId", companyId, "OrderNo", orderNo)));
        }

        int RowCompanyId(DataRow row)
        {
            if (row.Table.Columns.Contains("CompanyId") && !row.IsNull("CompanyId"))
                return BudgetDb.Int(row["CompanyId"]);
            return BusinessObject.ActiveSession?.ActiveCompany?.RecId ?? 0;
        }

        sealed class OrderMove
        {
            public OrderMove(DataRow row, string column, int orderNo)
            {
                Row = row;
                Column = column;
                OrderNo = orderNo;
            }

            public DataRow Row { get; }
            public string Column { get; }
            public int OrderNo { get; }
        }

        static bool IsDeleted(DataRow row)
        {
            return row.Table.Columns.Contains("IsDeleted") && !row.IsNull("IsDeleted") && System.Convert.ToBoolean(row["IsDeleted"]);
        }

        static int OrderOf(DataRow row, string column, DataRowVersion version)
        {
            if (!row.Table.Columns.Contains(column) || !row.HasVersion(version))
                return 0;
            object value = row[column, version];
            if (value == null || value == System.DBNull.Value)
                return 0;
            return BudgetDb.Int(value);
        }

        static void KeepSideOrder(DataRow row)
        {
            bool income = !row.IsNull("CDType") && BudgetDb.Int(row["CDType"]) == BudgetManagementConsts.CDTypeIncome;
            if (income)
            {
                BlankZero(row, IncomeOrder);
                Blank(row, ExpenseOrder);
            }
            else
            {
                Blank(row, IncomeOrder);
                BlankZero(row, ExpenseOrder);
            }
        }

        static void Blank(DataRow row, string column)
        {
            if (row.Table.Columns.Contains(column) && !row.IsNull(column))
                row[column] = System.DBNull.Value;
        }

        static void BlankZero(DataRow row, string column)
        {
            if (!row.Table.Columns.Contains(column) || row.IsNull(column))
                return;
            if (BudgetDb.Int(row[column]) <= 0)
                row[column] = System.DBNull.Value;
        }

        static bool IsNegative(DataRow row, string column)
        {
            return row.Table.Columns.Contains(column) && !row.IsNull(column) && System.Convert.ToInt64(row[column]) < 0;
        }
    }
}
