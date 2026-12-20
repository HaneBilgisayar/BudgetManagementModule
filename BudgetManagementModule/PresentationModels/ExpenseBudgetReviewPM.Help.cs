using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using LiveCore.Desktop.UI.Controls;
using ClosedXML.Excel;
using DevExpress.Xpf.Editors.Settings;
using DevExpress.Xpf.Grid;
using Prism.Ioc;
using Sentez.BudgetManagementModule;
using Sentez.Common.Commands;
using Sentez.Common.SystemServices;
using Sentez.Common.ModuleBase;
using Sentez.Common.PresentationModels;
using Sentez.Data.BusinessObjects;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Gider bütçesi. Dört alt rapor aynı okumayı kullanır.</summary>

    public sealed partial class ExpenseBudgetReviewPM : BudgetPMBase
    {
        void ShowCalculation()
        {
            DataTable table = new DataTable();
            table.Columns.Add("Sıra");
            table.Columns.Add("Kalem");
            table.Columns.Add("Bütçe");
            table.Columns.Add("Fiili");
            string grain = _shape == ExpenseBudgetReviewEngine.ShapeCost ? "masraf yeri"
                : _shape == ExpenseBudgetReviewEngine.ShapeProject ? "proje"
                : _shape == ExpenseBudgetReviewEngine.ShapeAccount ? "hesap"
                : "ana grup";
            int no = 1;
            if (_page?.Body != null)
            {
                foreach (DataRow row in _page.Body.Rows)
                {
                    string look = Convert.ToString(row["Look"]) ?? string.Empty;
                    if (look == "Actual")
                        continue;
                    string label = TextOf(row, "Label");
                    if (label.Length == 0)
                        label = TextOf(row, "Account");
                    if (label.Length == 0)
                        label = TextOf(row, "Group");
                    string budget;
                    string actual;
                    if (look == "Group" || label.IndexOf("toplam", StringComparison.CurrentCultureIgnoreCase) >= 0)
                    {
                        budget = "Görünen satırların toplamı";
                        actual = "Görünen satırların toplamı";
                    }
                    else
                    {
                        budget = "Onaylı gider bütçesi, " + grain + " " + label;
                        actual = "Gerçekleşen muhasebe fişi, " + grain + " " + label;
                    }
                    table.Rows.Add(no.ToString(CultureInfo.InvariantCulture), label, budget, actual);
                    no++;
                }
            }
            DataGrid grid = new DataGrid
            {
                ItemsSource = table.DefaultView,
                AutoGenerateColumns = true,
                IsReadOnly = true
            };
            grid.LoadingRow += (s, e) =>
            {
                if (e.Row.Item is DataRowView view && Convert.ToString(view["Bütçe"]) == "Görünen satırların toplamı")
                    e.Row.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FDE047"));
            };
            new Window
            {
                Title = "Hesaplama Tablosu",
                Width = 860,
                Height = 560,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = grid
            }.ShowDialog();
        }

        static string TextOf(DataRow row, string field)
        {
            if (!row.Table.Columns.Contains(field) || row[field] == DBNull.Value)
                return string.Empty;
            return Convert.ToString(row[field]) ?? string.Empty;
        }

        void ShowHelp()
        {
            TextBlock text = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(16),
                FontSize = 14,
                Text =
                    (string.IsNullOrWhiteSpace(InfoText) ? "" : InfoText.Trim() + "\r\n\r\n") +
                    "Giderler ana grup bazında\r\n\r\n" +
                    "Bu rapor ana sayfadaki Bütçe Tabloları bölümündedir. Düzeni masraf yeri raporuyla aynıdır. Üstte proje sekmeleri durur. İlk sekme Toplamdır. Satır, bütçe ana grup kartının kodu ve adıdır. Tutar, o gruba yazılmış gider bütçe satırlarının ay toplamıdır. Alttaki Toplam; bütçe, fiili, fark ve sapmayı görünen satırlardan hesaplar.\r\n\r\n" +
                    "Dönem\r\n\r\n" +
                    "Aylık, dönemsel ve yıllık aynı kolon düzenidir. Fiili, grubun gerçekleşen giderini bütçenin yanına koyar."
            };
            new Window
            {
                Title = "a) Ana grup",
                Width = 720,
                Height = 480,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = new ScrollViewer { Content = text }
            }.ShowDialog();
        }
    }
}
