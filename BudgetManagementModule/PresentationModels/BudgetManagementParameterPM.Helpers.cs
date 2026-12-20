using Sentez.Common.PresentationModels;
using System;
using System.Collections.Generic;
using System.Data;

namespace BudgetManagementModule.PresentationModels
{
    public partial class BudgetManagementParameterPM : PMDesktop
    {
        static bool StatementLine(string code, string name)
        {
            string key = (code ?? "").Trim();
            if (key.Length == 0)
                return false;
            if (key.StartsWith("GL", StringComparison.OrdinalIgnoreCase) || key.StartsWith("GD", StringComparison.OrdinalIgnoreCase))
                return true;
            if (key.EndsWith("TOP", StringComparison.OrdinalIgnoreCase))
                return true;
            return (name ?? "").IndexOf("Toplam", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static List<DataRow> CurrentRows(DataTable table)
        {
            List<DataRow> list = new List<DataRow>();
            if (table == null)
                return list;
            foreach (DataRow row in table.Rows)
            {
                if (row.RowState == DataRowState.Deleted || row.RowState == DataRowState.Detached)
                    continue;
                list.Add(row);
            }
            return list;
        }

        static string Cell(DataRow row, string column)
        {
            if (row == null || row.IsNull(column))
                return "";
            return Convert.ToString(row[column]).Trim();
        }

        static bool Flag(DataRow row, string column)
        {
            if (row == null || row.IsNull(column))
                return true;
            object value = row[column];
            if (value is bool bit)
                return bit;
            string text = Convert.ToString(value).Trim();
            return text != "0" && !text.Equals("False", StringComparison.OrdinalIgnoreCase);
        }

        static byte MirrorStep(string code)
        {
            string key = Fold(code);
            return key == "TONAJ" || key == "KUR" ? (byte)0 : (byte)4;
        }

        static string MirrorKind(string code, string lineCode)
        {
            string key = Fold(code);
            string line = Fold(lineCode);
            if (key == "KUR" || key == "FX_GELIR" || key == "EBDVZ" || key == "DGKG" || line == "KUR" || line == "FX_GELIR" || line == "EBITDA_EUR" || line == "FX_GIDER_KG")
                return "ForexRate";
            if (key == "EBORAN" || line == "EBITDA_PCT")
                return "Rate";
            if (key == "TONAJ" || line.EndsWith("_KG", StringComparison.Ordinal))
                return "Quantity";
            return "Amount";
        }

        static string Fold(string code)
        {
            return (code ?? "").Trim().ToUpperInvariant().Replace('Ç', 'C').Replace('ç', 'C');
        }

        static bool IsSystemCode(string code)
        {
            string key = Fold(code);
            return key == "GGTOP" || key == "GDTOP" || key == "GCTOP";
        }
    }
}
