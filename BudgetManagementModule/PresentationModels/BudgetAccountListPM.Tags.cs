using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using ClosedXML.Excel;
using DevExpress.Data;
using DevExpress.Data.Filtering;
using DevExpress.Data.Filtering.Helpers;
using DevExpress.Xpf.Core.ConditionalFormatting;
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>
    /// Gelir ve gider hesap kartları: bütçe grup kodu ve etiket kodu satırda açılır listeden değişir.
    /// Kolon süzgeci kimlik yerine kod ve ad kolonlarını listeler. İki ekran da bu sınıfı kullanır.
    /// </summary>

    public abstract partial class BudgetAccountListPM : BudgetPMBase
    {
        DataTable LoadTags()
        {
            _tagReadFailure = null;
            if (!_tagColumn)
                return EmptyTags();
            try
            {
                return BudgetDb.QueryLive("BudgetTags", @"
SELECT v.RecId, ISNULL(v.CodeValue, N'') AS CodeValue, ISNULL(v.Explanation, N'') AS Explanation
FROM Meta_DataFieldValue v WITH (NOLOCK)
INNER JOIN Meta_DataField f WITH (NOLOCK) ON f.RecId = v.FieldId
WHERE f.TableName = N'Erp_GLAccount' AND f.FieldName = N'UD_ButceEtiket'
ORDER BY v.CodeValue");
            }
            catch (Exception ex)
            {
                _tagReadFailure = ReadFailure(ex);
                Warn(_tagReadFailure);
                return EmptyTags();
            }
        }

        static DataTable EmptyTags()
        {
            DataTable table = new DataTable("BudgetTags");
            table.Columns.Add("RecId", typeof(int));
            table.Columns.Add("CodeValue", typeof(string));
            table.Columns.Add("Explanation", typeof(string));
            return table;
        }

        static DataTable LookupTable()
        {
            DataTable table = new DataTable("Lookup");
            table.Columns.Add("RecId", typeof(int));
            table.Columns.Add("Display", typeof(string));
            return table;
        }

        void ReplaceLookup(string name, DataTable table)
        {
            if (Lists != null && Lists.Contains(name))
                Lists.ClearValues(name);
            BudgetLookupData.SetStatic(Lists, name, table);
        }

        static bool HasColumn(string table, string column)
        {
            object value = BudgetDb.Scalar("SELECT COL_LENGTH(@T, @C)", BudgetDb.Args("T", table, "C", column));
            return value != null && value != DBNull.Value;
        }

        internal static string Caption(string key)
        {
            return Text(key);
        }
    }
}
