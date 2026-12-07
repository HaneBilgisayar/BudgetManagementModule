using System;
using System.Collections.Generic;

namespace BudgetManagementModule.Common
{
    /// <summary>Erp_Invoice kolon varlığı. Oturumda kolon başına bir kez okunur.</summary>
    public static class InvoiceColumns
    {
        static readonly Dictionary<string, bool> Found = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        public static bool Exists(string column)
        {
            if (string.IsNullOrEmpty(column))
                return false;
            lock (Found)
            {
                if (Found.TryGetValue(column, out bool found))
                    return found;
                object value = BudgetDb.Scalar("SELECT COL_LENGTH(N'Erp_Invoice', @C)", BudgetDb.Args("C", column));
                found = value != null && value != DBNull.Value;
                Found[column] = found;
                return found;
            }
        }
    }
}
