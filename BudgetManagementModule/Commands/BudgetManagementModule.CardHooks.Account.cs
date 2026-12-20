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
        /// <summary>
        /// Hesap kartındaki UD_ButceEtiket bigint'tir ve Meta_DataFieldValue.RecId tutar.
        /// Hazır liste seçimde CodeValue (ör. GÇ00) döndürür; satıra yazılınca biçim hatası oluşur.
        /// </summary>
        static bool GLAccountPm_OnCommand(PMBase pm, PmParam parameter, ISysCommandParam commandParam)
        {
            if (commandParam == null || !string.Equals(commandParam.cmdName, "ListCommand", StringComparison.OrdinalIgnoreCase))
                return false;
            PMDesktop desktop = pm as PMDesktop;
            BusinessObjectBase bo = pm?.ActiveBO as BusinessObjectBase;
            if (desktop == null || bo == null)
                return false;

            string field;
            try
            {
                field = desktop.GetFocusedField();
            }
            catch (Exception ex)
            {
                TraceCardHook("GLAccountPm_OnCommand", ex);
                return false;
            }
            if (!string.Equals(field, "UD_ButceEtiket", StringComparison.OrdinalIgnoreCase))
                return false;

            DataRow row = bo.CurrentRow?.Row;
            if (row == null || row.RowState == DataRowState.Deleted || row.RowState == DataRowState.Detached || !row.Table.Columns.Contains("UD_ButceEtiket"))
                return false;
            Type columnType = row.Table.Columns["UD_ButceEtiket"].DataType;
            if (columnType != typeof(long) && columnType != typeof(int) && columnType != typeof(short))
                return false;

            PolicyParams policy = new PolicyParams
            {
                FieldName = "Erp_GLAccount#UD_ButceEtiket",
                ResultFieldName = "RecId",
                PmName = pm.PmName,
                ActiveBO = bo
            };
            pm.sysMng.ActWndMng.ShowReport(
                "Meta_DataFieldValueCodeValueList",
                true,
                result => WriteBudgetTag(bo, columnType, result),
                new DlgArgs("UD_ButceEtiket"),
                null,
                policy,
                "WorkListW",
                ReportWorkMode.ChoseList);
            return true;
        }

        static void WriteBudgetTag(BusinessObjectBase bo, Type columnType, DlgArgs result)
        {
            if (result?.DlgReturnValue == null || result.DlgReturnValue == DBNull.Value)
                return;
            DataRow row = bo?.CurrentRow?.Row;
            if (row == null || row.RowState == DataRowState.Deleted || row.RowState == DataRowState.Detached || !row.Table.Columns.Contains("UD_ButceEtiket"))
                return;

            long id;
            object returned = result.DlgReturnValue;
            if (returned is long || returned is int || returned is short)
                id = Convert.ToInt64(returned);
            else if (!long.TryParse(Convert.ToString(returned), out id) || id <= 0)
                id = BudgetTagId(Convert.ToString(returned));
            if (id <= 0)
                return;

            if (columnType == typeof(int))
                row["UD_ButceEtiket"] = Convert.ToInt32(id);
            else if (columnType == typeof(short))
                row["UD_ButceEtiket"] = Convert.ToInt16(id);
            else
                row["UD_ButceEtiket"] = id;
        }

        static long BudgetTagId(string code)
        {
            code = (code ?? string.Empty).Trim();
            if (code.Length == 0)
                return 0;
            object value = BudgetDb.Scalar(
                @"SELECT TOP 1 v.RecId
FROM Meta_DataFieldValue v WITH (NOLOCK)
INNER JOIN Meta_DataField f WITH (NOLOCK) ON f.RecId = v.FieldId
WHERE f.TableName = N'Erp_GLAccount' AND f.FieldName = N'UD_ButceEtiket' AND v.CodeValue = @Code",
                BudgetDb.Args("Code", code));
            long id;
            return value != null && long.TryParse(Convert.ToString(value), out id) ? id : 0;
        }
    }
}
