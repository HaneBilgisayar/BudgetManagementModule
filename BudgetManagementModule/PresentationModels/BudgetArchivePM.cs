using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Data;
using System.Text;
using System.Windows;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    public sealed class ArchiveModule : INotifyPropertyChanged
    {
        public string Key { get; }
        public string Caption { get; }
        public string Hint { get; }

        bool _selected = true;
        public bool IsSelected
        {
            get { return _selected; }
            set
            {
                if (_selected == value)
                    return;
                _selected = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        public ArchiveModule(string key, string caption, string hint)
        {
            Key = key;
            Caption = caption;
            Hint = hint;
        }
    }

    /// <summary>Başka veritabanındaki fiili yılı okuyup bu oturumun veritabanına yazar.</summary>
    public class BudgetArchivePM : BudgetPMBase
    {
        readonly Dictionary<string, CompanyPick> _companies = new Dictionary<string, CompanyPick>();
        List<BudgetArchiveService.ArchiveStep> _steps;
        string _signature;

        public ObservableCollection<ArchiveModule> Modules { get; } = new ObservableCollection<ArchiveModule>();

        public List<string> Databases { get; private set; } = new List<string>();
        public List<string> Companies { get; private set; } = new List<string>();

        string _database;
        public string SelectedDatabase
        {
            get { return _database; }
            set
            {
                if (_database == value)
                    return;
                bool had = _signature != null;
                _database = value;
                OnPropertyChanged(nameof(SelectedDatabase));
                string error = LoadCompanies();
                ClearShown();
                if (error != null)
                    StatusText = error;
                else if (had)
                    StatusText = Text("Seçim değişti. Verileri yeniden gösterin.");
                else if (!string.IsNullOrEmpty(_database))
                    StatusText = Companies.Count.ToString() + " " + Text("şirket.");
            }
        }

        string _company;
        public string SelectedCompany
        {
            get { return _company; }
            set
            {
                if (_company == value)
                    return;
                bool had = _signature != null;
                _company = value;
                OnPropertyChanged(nameof(SelectedCompany));
                ClearShown();
                if (had)
                    StatusText = Text("Seçim değişti. Verileri yeniden gösterin.");
            }
        }

        public DataView InvoiceView { get; private set; }
        public DataView DespatchView { get; private set; }
        public DataView CategoryView { get; private set; }
        public DataView IncomeView { get; private set; }
        public DataView ExpenseView { get; private set; }
        public DataView ForexView { get; private set; }
        public DataView AssetView { get; private set; }

        string _targetText = string.Empty;
        public string TargetText
        {
            get { return _targetText; }
            private set { _targetText = value; OnPropertyChanged(nameof(TargetText)); }
        }

        string _status = string.Empty;
        public string StatusText
        {
            get { return _status; }
            private set { _status = value ?? string.Empty; OnPropertyChanged(nameof(StatusText)); }
        }

        public BudgetArchivePM(IContainerExtension container)
            : base(container)
        {
            Modules.Add(new ArchiveModule(BudgetArchiveService.InvoiceKey, Text("1. Satış - Dağıtım"), Text("Kod cari hesap. Miktar kilo, tutar fatura alt toplam.")));
            Modules.Add(new ArchiveModule(BudgetArchiveService.DespatchKey, Text("2. Malzeme Yönetimi"), Text("Kod cari hesap, ek kategori. Miktar kilo, tutar irsaliye satır toplamı.")));
            Modules.Add(new ArchiveModule(BudgetArchiveService.IncomeKey, Text("3. Genel Muhasebe Gelir"), Text("Kod muhasebe hesabı, grup hedef kartın ana grubu. Borç ve alacak.")));
            Modules.Add(new ArchiveModule(BudgetArchiveService.ExpenseKey, Text("4. Genel Muhasebe Gider"), Text("Kod hesap, ek masraf yeri, ek ad proje. Grup hedef masraf yerinden, yoksa hesaptan.")));
            Modules.Add(new ArchiveModule(BudgetArchiveService.ForexKey, Text("5. Döviz"), Text("Kod döviz, kur aylık ortalama.")));
            Modules.Add(new ArchiveModule(BudgetArchiveService.AssetKey, Text("6. Sabit Kıymet"), Text("Dönem amortismanı. Kod kıymet, ek gider hesabı, ek ad proje.")));
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(4031, "BudgetArchiveShowCommand", Text("Göster"), p => Show(), null);
            CmdList.AddCmd(4034, "BudgetArchiveWriteCommand", Text("Veritabanına yaz"), p => Write(), null);
        }

        public override void Init()
        {
            base.Init();
            if (!YearList.Contains(2025))
                YearList.Add(2025);
            YearList.Sort((a, b) => b.CompareTo(a));
            if (Year != 2025)
                Year = 2025;
            TargetText = TargetLabel();
            string databaseError = null;
            string skipped = null;
            try
            {
                Databases = BudgetArchiveService.ListDatabases(out skipped);
            }
            catch (Exception ex)
            {
                Databases = new List<string>();
                databaseError = ex.Message;
            }
            OnPropertyChanged(nameof(Databases));
            if (!string.IsNullOrEmpty(databaseError))
                StatusText = databaseError;
            else if (!string.IsNullOrEmpty(skipped))
                StatusText = skipped;
            else
                StatusText = Text("Kaynak veritabanını ve şirketi seçin. Göster, seçilen modülleri sekmelere yazar.");
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = Text("Bütçe Arşiv İşlemleri");
        }

        protected override void OnYearChanged()
        {
            if (_signature == null)
                return;
            ClearShown();
            StatusText = Text("Yıl değişti. Verileri yeniden gösterin.");
        }

        string LoadCompanies()
        {
            Companies = new List<string>();
            _companies.Clear();
            string error = null;
            if (!string.IsNullOrEmpty(_database) && Databases.Contains(_database))
            {
                try
                {
                    DataTable table = BudgetArchiveService.Companies(_database);
                    foreach (DataRow row in table.Rows)
                    {
                        CompanyPick pick = new CompanyPick
                        {
                            Id = BudgetDb.Int(row["RecId"]),
                            Code = BudgetDb.Str(row["CompanyCode"]).Trim(),
                            Name = BudgetDb.Str(row["CompanyName"]).Trim()
                        };
                        pick.Caption = pick.Code.Length == 0 ? pick.Name : pick.Code + " — " + pick.Name;
                        if (pick.Caption.Length == 0)
                            pick.Caption = pick.Id.ToString();
                        if (_companies.ContainsKey(pick.Caption))
                            pick.Caption = pick.Caption + " (" + pick.Id + ")";
                        _companies[pick.Caption] = pick;
                        Companies.Add(pick.Caption);
                    }
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                }
            }
            OnPropertyChanged(nameof(Companies));
            SelectedCompany = null;
            return error;
        }

        void Show()
        {
            CompanyPick company = CurrentCompany();
            if (string.IsNullOrEmpty(SelectedDatabase) || !Databases.Contains(SelectedDatabase))
            {
                Warn(Text("Kaynak veritabanını seçin."));
                return;
            }
            if (company == null)
            {
                Warn(Text("Kaynak şirketi seçin."));
                return;
            }
            List<string> keys = SelectedKeys();
            if (keys.Count == 0)
            {
                Warn(Text("En az bir modül seçin."));
                return;
            }
            try
            {
                _steps = BudgetArchiveService.Read(SelectedDatabase, company.Id, BudgetDb.CompanyId, Year, keys);
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
                return;
            }
            _signature = Signature(company.Id, keys);
            BindTabs();
        }

        void Write()
        {
            if (!CanUpdateArchive)
            {
                Warn(Text("Arşiv veri güncelleme yetkisi yok."));
                return;
            }
            CompanyPick company = CurrentCompany();
            List<string> keys = SelectedKeys();
            if (_steps == null || company == null || Signature(company.Id, keys) != _signature)
            {
                Warn(Text("Önce verileri gösterin."));
                return;
            }
            foreach (BudgetArchiveService.ArchiveStep step in _steps)
            {
                if (!string.IsNullOrEmpty(step.Error))
                {
                    Warn(step.Error);
                    return;
                }
            }

            int unmatched = 0;
            StringBuilder lines = new StringBuilder();
            foreach (BudgetArchiveService.ArchiveStep step in _steps)
            {
                unmatched += step.Unmatched;
                lines.AppendLine(CaptionOf(step.Key) + ": " + step.Rows.Rows.Count + " " + Text("satır"));
            }
            string ask = Year + " " + Text("yılı seçilen modüller") + " " + TargetLabel()
                + " " + Text("şirketine yazılacak. Bu yılın aynı modül satırları silinip yeniden yazılır.")
                + Environment.NewLine + lines;
            if (unmatched > 0)
                ask += Text("Eşleşmeyen kart") + ": " + unmatched + ". " + Text("Kod yazılır, kart kimliği boş kalır.") + Environment.NewLine;
            if (!Confirm(ask))
                return;

            string error = BudgetArchiveService.Write(SelectedDatabase, company.Id, company.Code, Year, keys);
            if (error != null)
            {
                StatusText = error;
                Warn(error);
                return;
            }
            StatusText = Year + " " + Text("yılı") + " " + TargetLabel() + " " + Text("veritabanına yazıldı.");
            Info(StatusText);
        }

        void BindTabs()
        {
            InvoiceView = ViewOf(BudgetArchiveService.InvoiceKey);
            DespatchView = ViewOf(BudgetArchiveService.DespatchKey);
            CategoryView = CategoryOf(StepOf(BudgetArchiveService.DespatchKey)).DefaultView;
            IncomeView = ViewOf(BudgetArchiveService.IncomeKey);
            ExpenseView = ViewOf(BudgetArchiveService.ExpenseKey);
            ForexView = ViewOf(BudgetArchiveService.ForexKey);
            AssetView = ViewOf(BudgetArchiveService.AssetKey);
            OnPropertyChanged(nameof(InvoiceView));
            OnPropertyChanged(nameof(DespatchView));
            OnPropertyChanged(nameof(CategoryView));
            OnPropertyChanged(nameof(IncomeView));
            OnPropertyChanged(nameof(ExpenseView));
            OnPropertyChanged(nameof(ForexView));
            OnPropertyChanged(nameof(AssetView));
            StatusText = Summary();
            RefreshGrid("gridBudgetArchiveInvoice");
            RefreshGrid("gridBudgetArchiveDespatch");
            RefreshGrid("gridBudgetArchiveCategory");
            RefreshGrid("gridBudgetArchiveIncome");
            RefreshGrid("gridBudgetArchiveExpense");
            RefreshGrid("gridBudgetArchiveForex");
            RefreshGrid("gridBudgetArchiveAsset");
        }

        DataView ViewOf(string key)
        {
            BudgetArchiveService.ArchiveStep step = StepOf(key);
            if (step == null || step.Rows == null)
                return null;
            return step.Rows.DefaultView;
        }

        BudgetArchiveService.ArchiveStep StepOf(string key)
        {
            if (_steps == null)
                return null;
            foreach (BudgetArchiveService.ArchiveStep step in _steps)
            {
                if (step.Key == key)
                    return step;
            }
            return null;
        }

        string Summary()
        {
            if (_steps == null || _steps.Count == 0)
                return string.Empty;
            StringBuilder text = new StringBuilder();
            foreach (BudgetArchiveService.ArchiveStep step in _steps)
            {
                if (text.Length > 0)
                    text.Append("  ");
                text.Append(TabCaption(step.Key));
                text.Append(": ");
                if (!string.IsNullOrEmpty(step.Error))
                {
                    text.Append(step.Error);
                    continue;
                }
                text.Append(step.Rows.Rows.Count);
                text.Append(" ");
                text.Append(Text("satır"));
                if (step.Unmatched > 0)
                {
                    text.Append(", ");
                    text.Append(Text("eşleşmeyen"));
                    text.Append(" ");
                    text.Append(step.Unmatched);
                }
                string totals = Totals(step);
                if (totals.Length > 0)
                {
                    text.Append(", ");
                    text.Append(totals.Trim());
                }
            }
            BudgetArchiveService.ArchiveStep despatch = StepOf(BudgetArchiveService.DespatchKey);
            if (despatch != null && string.IsNullOrEmpty(despatch.Error) && CategoryView != null)
            {
                text.Append("  Kategori: ");
                text.Append(CategoryView.Count);
                text.Append(" ");
                text.Append(Text("grup"));
            }
            return text.ToString();
        }

        static string TabCaption(string key)
        {
            if (key == BudgetArchiveService.InvoiceKey)
                return "Fatura";
            if (key == BudgetArchiveService.DespatchKey)
                return "İrsaliye";
            if (key == BudgetArchiveService.IncomeKey)
                return "Gelir";
            if (key == BudgetArchiveService.ExpenseKey)
                return "Gider";
            if (key == BudgetArchiveService.AssetKey)
                return "Sabit Kıymet";
            return "Kur";
        }

        string Totals(BudgetArchiveService.ArchiveStep step)
        {
            if (step.Key == BudgetArchiveService.InvoiceKey || step.Key == BudgetArchiveService.DespatchKey)
                return Text("Miktar") + " " + Sum(step.Rows, "Miktar").ToString("N2") + ", " + Text("tutar") + " " + Sum(step.Rows, "Tutar").ToString("N2") + ". ";
            if (step.Key == BudgetArchiveService.IncomeKey)
                return Text("Alacak − borç") + " " + (Sum(step.Rows, "Alacak") - Sum(step.Rows, "Borc")).ToString("N2") + ". ";
            if (step.Key == BudgetArchiveService.ExpenseKey)
                return Text("Borç − alacak") + " " + (Sum(step.Rows, "Borc") - Sum(step.Rows, "Alacak")).ToString("N2") + ". ";
            if (step.Key == BudgetArchiveService.AssetKey)
                return Text("Tutar") + " " + Sum(step.Rows, "Tutar").ToString("N2") + ". ";
            return string.Empty;
        }

        static decimal Sum(DataTable table, string column)
        {
            decimal total = 0m;
            if (table == null || !table.Columns.Contains(column))
                return total;
            foreach (DataRow row in table.Rows)
                total += BudgetDb.Dec(row[column]);
            return total;
        }

        void ClearShown()
        {
            _steps = null;
            _signature = null;
            InvoiceView = null;
            DespatchView = null;
            CategoryView = null;
            IncomeView = null;
            ExpenseView = null;
            ForexView = null;
            AssetView = null;
            OnPropertyChanged(nameof(InvoiceView));
            OnPropertyChanged(nameof(DespatchView));
            OnPropertyChanged(nameof(CategoryView));
            OnPropertyChanged(nameof(IncomeView));
            OnPropertyChanged(nameof(ExpenseView));
            OnPropertyChanged(nameof(ForexView));
            OnPropertyChanged(nameof(AssetView));
        }

        static DataTable CategoryOf(BudgetArchiveService.ArchiveStep despatch)
        {
            DataTable table = new DataTable("BudgetArchiveCategory");
            table.Columns.Add("Sira", typeof(int));
            table.Columns.Add("Ay", typeof(int));
            table.Columns.Add("Kod", typeof(string));
            table.Columns.Add("Miktar", typeof(decimal));
            table.Columns.Add("Tutar", typeof(decimal));
            DataTable source = despatch == null ? null : despatch.Rows;
            if (source == null || !source.Columns.Contains("Ek"))
                return table;
            var sums = new Dictionary<string, decimal[]>();
            var order = new List<string>();
            foreach (DataRow row in source.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                string name = BudgetDb.Str(row["Ek"]);
                string key = month.ToString("D2") + "\t" + name;
                decimal[] pair;
                if (!sums.TryGetValue(key, out pair))
                {
                    pair = new decimal[2];
                    sums[key] = pair;
                    order.Add(key);
                }
                pair[0] += BudgetDb.Dec(row["Miktar"]);
                pair[1] += BudgetDb.Dec(row["Tutar"]);
            }
            order.Sort(StringComparer.CurrentCulture);
            int sira = 1;
            foreach (string key in order)
            {
                int tab = key.IndexOf('\t');
                DataRow row = table.NewRow();
                row["Sira"] = sira++;
                row["Ay"] = int.Parse(key.Substring(0, tab));
                row["Kod"] = key.Substring(tab + 1);
                row["Miktar"] = sums[key][0];
                row["Tutar"] = sums[key][1];
                table.Rows.Add(row);
            }
            return table;
        }

        List<string> SelectedKeys()
        {
            List<string> keys = new List<string>();
            foreach (ArchiveModule module in Modules)
            {
                if (module.IsSelected)
                    keys.Add(module.Key);
            }
            return keys;
        }

        string Signature(int companyId, IReadOnlyList<string> keys)
        {
            return Year + "|" + (SelectedDatabase ?? string.Empty) + "|" + companyId + "|" + string.Join(",", keys);
        }

        CompanyPick CurrentCompany()
        {
            if (string.IsNullOrEmpty(SelectedCompany))
                return null;
            CompanyPick pick;
            return _companies.TryGetValue(SelectedCompany, out pick) ? pick : null;
        }

        string CaptionOf(string key)
        {
            foreach (ArchiveModule module in Modules)
            {
                if (module.Key == key)
                    return module.Caption;
            }
            return key;
        }

        static string TargetLabel()
        {
            string db = BudgetDb.Session?.dbInfo?.DBName ?? string.Empty;
            string code = BudgetDb.Session?.ActiveCompany?.CompanyCode ?? string.Empty;
            string name = BudgetDb.Session?.ActiveCompany?.CompanyName ?? string.Empty;
            return (db + " / " + code + " — " + name).Trim();
        }

        sealed class CompanyPick
        {
            public int Id;
            public string Code;
            public string Name;
            public string Caption;
        }
    }
}
