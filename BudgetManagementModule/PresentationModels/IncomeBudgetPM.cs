using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>
    /// Muhasebe Gelir Bütçesi: tip 2 gelir fişleri. Çift tıklama Erp_BudgetItem kartını açar.
    /// İkinci sekme gelir tablosu kalem kataloğudur (manuel kalemler yazılır).
    /// </summary>
    public class IncomeBudgetPM : BudgetMatrixPMBase
    {
        public const string AccountList = "BudgetIncomeAccountList";
        public const string CatalogGridName = "gridIncomeCatalog";

        HashSet<int> _parentAccounts = new HashSet<int>();
        DataTable _catalog;
        bool _catalogLoading;

        public DataView CatalogView => _catalog?.DefaultView;

        public IncomeBudgetPM(IContainerExtension container)
            : base(container)
        {
        }

        protected override string ScreenTitle => Text("Muhasebe Gelir Bütçesi");

        protected override string AccountFilter => BudgetActualService.IncomeAccountFilter;

        protected override string AccountListName => AccountList;

        protected override byte CDType => BudgetManagementConsts.CDTypeIncome;

        protected override bool ShowBudgetHeaders => true;

        protected override void AfterHeaderLoad()
        {
            LoadCatalog();
        }

        protected override bool ActualIgnoresDimensions => true;

        protected override bool AddUnbudgetedActualRows => false;

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3711, "IncomeCatalogRefreshCommand", Text("Kalemleri Hesapla"), p => LoadCatalog(), null);
            CmdList.AddCmd(3712, "IncomeCatalogSaveCommand", Text("Manuel Kalemleri Kaydet"), p => SaveCatalog(), null);
        }

        protected override void LoadDimensionLists()
        {
            base.LoadDimensionLists();
            List<string> codes = AccountMap.Values.Select(a => BudgetDb.Str(a["AccountCode"])).ToList();
            _parentAccounts = new HashSet<int>(AccountMap.Values
                .Where(a => BudgetCdTypeRules.IsIncomeChartAccount(BudgetDb.Str(a["AccountCode"])))
                .Where(a =>
                {
                    string code = BudgetDb.Str(a["AccountCode"]);
                    return codes.Any(c => c.Length > code.Length && c.StartsWith(code, StringComparison.Ordinal));
                })
                .Select(a => ToInt(a["RecId"])));
        }

        protected override string ExtraBudgetFilter()
        {
            return string.Empty;
        }

        protected override void AfterBudgetLoaded(DataTable table, Dictionary<string, DataRow> lines)
        {
            foreach (DataRow account in AccountMap.Values)
            {
                int accountId = ToInt(account["RecId"]);
                if (_parentAccounts.Contains(accountId) || !BudgetCdTypeRules.IsIncomeChartAccount(BudgetDb.Str(account["AccountCode"])))
                    continue;
                string key = LineKey(accountId, 0, 0, 0, (int)BudgetLineKind.Amount);
                if (!lines.ContainsKey(key))
                    lines[key] = NewLine(table, accountId, 0, 0, 0, (int)BudgetLineKind.Amount);
            }
        }

        protected override void DescribeLine(DataRow row)
        {
            int accountId = ToInt(row["AccountId"]);
            AccountMap.TryGetValue(accountId, out DataRow account);
            string code = account != null ? BudgetDb.Str(account["AccountCode"]) : string.Empty;

            List<string> ancestors = AccountMap.Values
                .Where(a => _parentAccounts.Contains(ToInt(a["RecId"])) && ToInt(a["RecId"]) != accountId)
                .Where(a =>
                {
                    string parent = BudgetDb.Str(a["AccountCode"]);
                    return code.Length > parent.Length && code.StartsWith(parent, StringComparison.Ordinal);
                })
                .Select(a => "A" + ToInt(a["RecId"]))
                .ToList();

            row["RowKey"] = LineKey(row);
            row["GroupName"] = account != null && GroupMap.TryGetValue(ToInt(account["BudgetGroupId"]), out DataRow group) ? BudgetDb.Str(group["Display"]) : string.Empty;
            row["AccountName"] = account != null ? BudgetDb.Str(account["AccountName"]) : string.Empty;
            row["Ancestors"] = ancestors.Count > 0 ? "|" + string.Join("|", ancestors) + "|" : string.Empty;
            row["SortKey"] = code + "|1";
            row["Label"] = code;
        }

        protected override IEnumerable<KeyValuePair<string, string>> BuildGroups(List<DataRow> lines)
        {
            HashSet<string> keys = new HashSet<string>(lines.SelectMany(r => BudgetDb.Str(r["Ancestors"]).Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries)));
            foreach (string key in keys)
            {
                int accountId = ToInt(key.Substring(1));
                if (AccountMap.TryGetValue(accountId, out DataRow account))
                    yield return new KeyValuePair<string, string>(key, BudgetDb.Str(account["AccountCode"]) + " - " + BudgetDb.Str(account["AccountName"]));
            }
        }

        protected override string GroupSortKey(string groupKey)
        {
            int accountId = ToInt(groupKey.Substring(1));
            return AccountMap.TryGetValue(accountId, out DataRow account) ? BudgetDb.Str(account["AccountCode"]) + "|0" : "~";
        }

        protected override bool ValidateAccount(DataRow row)
        {
            if (!base.ValidateAccount(row))
                return false;
            if (_parentAccounts.Contains(ToInt(row["AccountId"])))
            {
                row["AccountId"] = 0;
                Warn(Text("Alt hesabı olan üst hesaba tutar yazılmaz. Tutarı alt hesaba yazın."));
                return false;
            }
            return true;
        }

        public override void CreateSkeleton()
        {
            if (!AccountMap.Values.Any(a => BudgetCdTypeRules.IsIncome6(BudgetDb.Str(a["AccountCode"]))))
            {
                Warn(Text("6 ile başlayan hesap bulunamadı."));
                return;
            }
            LoadMatrix();
            StatusText = Text("6 ile başlayan bütün alt hesaplar listelendi. Tutarları girip kaydedin.");
        }

        public override void LoadMatrix()
        {
            base.LoadMatrix();
            LoadCatalog();
        }

        void LoadCatalog()
        {
            _catalogLoading = true;
            try
            {
                Dictionary<string, decimal[]> months = new Dictionary<string, decimal[]>(StringComparer.OrdinalIgnoreCase);
                foreach (KeyValuePair<string, decimal[]> item in IncomeBudgetCatalog.ReadManual(Year))
                    months[item.Key] = item.Value;
                foreach (KeyValuePair<string, decimal[]> item in IncomeBudgetCatalog.ReadLinked(Year))
                    months[item.Key] = item.Value;
                IncomeBudgetCatalog.Compute(months);

                DataTable table = new DataTable("IncomeCatalog");
                table.Columns.Add("LineCode", typeof(string));
                table.Columns.Add("Item", typeof(string));
                table.Columns.Add("Account", typeof(string));
                table.Columns.Add("LineName", typeof(string));
                table.Columns.Add("SourceText", typeof(string));
                table.Columns.Add("CanEdit", typeof(bool));
                for (int m = 1; m <= 12; m++)
                    table.Columns.Add(BudgetManagementConsts.MonthColumn(m), typeof(decimal));
                table.Columns.Add("Total", typeof(decimal));

                foreach (IncomeBudgetLine line in IncomeBudgetCatalog.Lines)
                {
                    DataRow row = table.NewRow();
                    row["LineCode"] = line.Code;
                    row["Item"] = line.Item;
                    row["Account"] = line.Account;
                    row["LineName"] = line.Name;
                    row["SourceText"] = SourceText(line);
                    row["CanEdit"] = line.CanEdit;
                    decimal factor = line.IsPercent ? 100m : 1m;
                    for (int m = 1; m <= 12; m++)
                        row[BudgetManagementConsts.MonthColumn(m)] = decimal.Round(months[line.Code][m] * factor, 2, MidpointRounding.AwayFromZero);
                    row["Total"] = decimal.Round(IncomeBudgetCatalog.TotalOf(line, months) * factor, 2, MidpointRounding.AwayFromZero);
                    table.Rows.Add(row);
                }
                table.AcceptChanges();

                if (_catalog != null)
                    _catalog.ColumnChanged -= Catalog_ColumnChanged;
                _catalog = table;
                _catalog.ColumnChanged += Catalog_ColumnChanged;
                OnPropertyChanged(nameof(CatalogView));
                RefreshGrid(CatalogGridName);
            }
            finally
            {
                _catalogLoading = false;
            }
        }

        static string SourceText(IncomeBudgetLine line)
        {
            switch (line.Source)
            {
                case IncomeBudgetSource.Manual: return Text("Manuel");
                case IncomeBudgetSource.Link: return Text("Bütçeden");
                case IncomeBudgetSource.Sum: return Text("Toplam");
                default: return line.IsPercent ? Text("Oran (%)") : Text("Formül");
            }
        }

        void Catalog_ColumnChanged(object sender, DataColumnChangeEventArgs e)
        {
            if (_catalogLoading || e.Column.ColumnName == "Total")
                return;
            if (!(e.Row["CanEdit"] is bool canEdit) || !canEdit)
            {
                _catalogLoading = true;
                try
                {
                    e.Row.RejectChanges();
                }
                finally
                {
                    _catalogLoading = false;
                }
                Warn(Text("Bu kalem hesaplanır. Yalnız manuel kalemler yazılır."));
            }
        }

        void SaveCatalog()
        {
            if (_catalog == null)
                return;
            FCtrl<LiveGridControl>(CatalogGridName)?.View?.CommitEditing();

            Dictionary<string, decimal[]> values = new Dictionary<string, decimal[]>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in LiveRows(_catalog).Where(r => r.RowState == DataRowState.Modified && (bool)r["CanEdit"]))
            {
                decimal[] months = new decimal[13];
                for (int m = 1; m <= 12; m++)
                    months[m] = ToDec(row[BudgetManagementConsts.MonthColumn(m)]);
                values[BudgetDb.Str(row["LineCode"])] = months;
            }
            if (values.Count == 0)
            {
                Info(Text("Kaydedilecek satır yok"));
                return;
            }

            string error = IncomeBudgetCatalog.SaveManual(Year, values);
            if (error != null)
            {
                Warn(error);
                return;
            }
            Info(string.Format(Text("{0} kayıt yazıldı"), values.Count));
            LoadCatalog();
        }
    }
}
