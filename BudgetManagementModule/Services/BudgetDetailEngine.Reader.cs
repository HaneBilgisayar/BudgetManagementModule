using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    public static partial class BudgetDetailEngine
    {
        public static decimal[] ActualTonnageMonths(int companyId, int year)
        {
            return BudgetDetailReader.ActualTonnageMonths(companyId, year);
        }
    }
}
