using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DevExpress.Xpf.Editors.Settings;
using DevExpress.Xpf.Grid;
using BudgetManagementModule.BoExtensions;
using BudgetManagementModule.Common;
using BudgetManagementModule.Models;
using BudgetManagementModule.WorkList;
using BudgetManagementModule.PresentationModels;
using Sentez.Common.ModuleBase;
using LiveCore.Desktop.Common;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;
using Sentez.Common;
using Sentez.Common.Commands;
using Sentez.Common.PresentationModels;
using Reeb.SqlOM;
using Sentez.Common.Report;
using Sentez.Common.SqlBuilder;
using Sentez.Common.Utilities;
using Sentez.Data.BusinessObjects;
using Sentez.Localization;

namespace Sentez.BudgetManagementModule
{

    public partial class BudgetManagementModule
    {
        static void WireCostCenterBudget(PMBase pm, UserControl view)
        {
            BusinessObjectBase bo = pm?.ActiveBO as BusinessObjectBase;
            if (view == null || bo == null)
                return;
            WireCostCenterPick(pm, bo, view, "BudgetGroupCodeEdit", "BudgetGroupPickButton", "BudgetGroupNameLabel", "BudgetGroupId", BudgetGroupPickList.ListName, false);
            WireCostCenterPick(pm, bo, view, "BudgetReportCodeEdit", "BudgetReportPickButton", "BudgetReportNameLabel", "BudgetReportId", BudgetReportCardPickList.ListName, true);
        }

        static void WireCostCenterPick(PMBase pm, BusinessObjectBase bo, UserControl view, string codeName, string buttonName, string labelName, string idColumn, string listName, bool coverOnly)
        {
            LiveTextEdit codeEdit = LogicalTreeHelper.FindLogicalNode(view, codeName) as LiveTextEdit;
            LiveButton pickButton = LogicalTreeHelper.FindLogicalNode(view, buttonName) as LiveButton;
            LiveLabel nameLabel = LogicalTreeHelper.FindLogicalNode(view, labelName) as LiveLabel;
            if (codeEdit == null || pickButton == null || nameLabel == null)
                return;

            bool refreshing = false;

            long ReadId()
            {
                DataRow row = bo.CurrentRow?.Row;
                if (row == null || row.RowState == DataRowState.Deleted || row.RowState == DataRowState.Detached || !row.Table.Columns.Contains(idColumn) || row.IsNull(idColumn))
                    return 0;
                long id;
                return long.TryParse(Convert.ToString(row[idColumn]), out id) ? id : 0;
            }

            void Show(long groupId)
            {
                refreshing = true;
                try
                {
                    if (groupId <= 0)
                    {
                        codeEdit.Text = string.Empty;
                        nameLabel.Content = string.Empty;
                        return;
                    }
                    DataTable table = BudgetDb.Query("BudgetGroupById",
                        "SELECT TOP 1 BudgetGroupCode, BudgetGroupName FROM Erp_BudgetMainGroup WITH (NOLOCK) WHERE RecId = @RecId AND ISNULL(IsDeleted, 0) = 0",
                        BudgetDb.Args("RecId", groupId));
                    if (table.Rows.Count == 0)
                    {
                        codeEdit.Text = string.Empty;
                        nameLabel.Content = string.Empty;
                        return;
                    }
                    codeEdit.Text = Convert.ToString(table.Rows[0]["BudgetGroupCode"]).Trim();
                    nameLabel.Content = Convert.ToString(table.Rows[0]["BudgetGroupName"]).Trim();
                }
                finally
                {
                    refreshing = false;
                }
            }

            void Write(long groupId, string code, string name)
            {
                DataRow row = bo.CurrentRow?.Row;
                if (row == null || row.RowState == DataRowState.Deleted || row.RowState == DataRowState.Detached || !row.Table.Columns.Contains(idColumn))
                    return;
                if (groupId <= 0)
                    row[idColumn] = DBNull.Value;
                else if (row.Table.Columns[idColumn].DataType == typeof(int))
                    row[idColumn] = Convert.ToInt32(groupId);
                else if (row.Table.Columns[idColumn].DataType == typeof(short))
                    row[idColumn] = Convert.ToInt16(groupId);
                else
                    row[idColumn] = groupId;
                refreshing = true;
                try
                {
                    codeEdit.Text = code ?? string.Empty;
                    nameLabel.Content = name ?? string.Empty;
                }
                finally
                {
                    refreshing = false;
                }
            }

            DataTable FindByCode(string code)
            {
                short budgetType = coverOnly ? BudgetManagementConsts.CoverBudgetType : BudgetManagementConsts.GLAccountBudgetType;
                string sql = "SELECT TOP 1 RecId, BudgetGroupCode, BudgetGroupName FROM Erp_BudgetMainGroup WITH (NOLOCK) WHERE CompanyId = @CompanyId AND ISNULL(IsDeleted, 0) = 0 AND BudgetGroupCode = @Code AND BudgetType = @BudgetType";
                return BudgetDb.Query("BudgetGroupByCode", sql, BudgetDb.Args("CompanyId", BudgetDb.CompanyId, "Code", code, "BudgetType", budgetType));
            }

            void Apply(string code, string name, long groupId)
            {
                if (groupId <= 0)
                    return;
                Write(groupId, code, name);
            }

            void OpenList()
            {
                if (pm.sysMng?.ActWndMng == null || bo.CurrentRow?.Row == null)
                    return;
                pm.sysMng.ActWndMng.ShowReport(
                    listName,
                    true,
                    result =>
                    {
                        string returned = Convert.ToString(result?.DlgReturnValue).Trim();
                        if (returned.Length == 0)
                            return;
                        DataTable found = FindByCode(returned);
                        if (found.Rows.Count == 0)
                        {
                            long id;
                            if (!long.TryParse(returned, out id) || id <= 0)
                                return;
                            short budgetType = coverOnly ? BudgetManagementConsts.CoverBudgetType : BudgetManagementConsts.GLAccountBudgetType;
                            DataTable byId = BudgetDb.Query("BudgetGroupById",
                                "SELECT TOP 1 RecId, BudgetGroupCode, BudgetGroupName FROM Erp_BudgetMainGroup WITH (NOLOCK) WHERE RecId = @RecId AND ISNULL(IsDeleted, 0) = 0 AND BudgetType = @BudgetType",
                                BudgetDb.Args("RecId", id, "BudgetType", budgetType));
                            if (byId.Rows.Count == 0)
                                return;
                            found = byId;
                        }
                        Apply(Convert.ToString(found.Rows[0]["BudgetGroupCode"]).Trim(), Convert.ToString(found.Rows[0]["BudgetGroupName"]).Trim(), Convert.ToInt64(found.Rows[0]["RecId"]));
                    },
                    new DlgArgs("BudgetGroupCode"),
                    null,
                    new PolicyParams(),
                    "WorkListW",
                    ReportWorkMode.ChoseList);
            }

            void ApplyTypedCode()
            {
                if (refreshing)
                    return;
                DataRow row = bo.CurrentRow?.Row;
                if (row == null || row.RowState == DataRowState.Deleted || row.RowState == DataRowState.Detached || !row.Table.Columns.Contains(idColumn))
                    return;
                string code = (codeEdit.Text ?? string.Empty).Trim();
                if (code.Length == 0)
                {
                    Write(0, string.Empty, string.Empty);
                    return;
                }
                DataTable found = FindByCode(code);
                if (found.Rows.Count == 0)
                {
                    Show(ReadId());
                    return;
                }
                Apply(Convert.ToString(found.Rows[0]["BudgetGroupCode"]).Trim(), Convert.ToString(found.Rows[0]["BudgetGroupName"]).Trim(), Convert.ToInt64(found.Rows[0]["RecId"]));
            }

            pickButton.Click += (sender, e) => OpenList();
            codeEdit.PreviewKeyDown += (sender, e) =>
            {
                if (e.Key != Key.F9 && e.Key != Key.F10)
                    return;
                e.Handled = true;
                OpenList();
            };
            codeEdit.LostFocus += (sender, e) => ApplyTypedCode();
            if (bo is INotifyPropertyChanged notify)
            {
                notify.PropertyChanged += (sender, e) =>
                {
                    if (e.PropertyName == "CurrentRow")
                        Show(ReadId());
                };
            }
            Show(ReadId());
        }
    }
}
