using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Windows;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Kapak satır şablonu: ICMAL / KAPAK sekmeleri, satır düzenleme ve varsayılana dönüş.</summary>
    public class CoverTemplatePM : BudgetPMBase
    {
        const string GridName = "gridCoverTemplate";

        DataTable _lines;
        bool _dirty;

        public DataView LinesView => _lines?.DefaultView;

        string _reportCode = CoverReportCodes.Icmal;
        public string ReportCode
        {
            get { return _reportCode; }
            set
            {
                if (string.Equals(_reportCode, value, StringComparison.OrdinalIgnoreCase))
                    return;
                if (_dirty && !Confirm(Text("Kayıt edilmemiş değişiklikler var. Sekme değiştirilsin mi?")))
                {
                    OnPropertyChanged(nameof(ReportCode));
                    OnPropertyChanged(nameof(IsIcmalTab));
                    OnPropertyChanged(nameof(IsKapakTab));
                    return;
                }
                _reportCode = value;
                OnPropertyChanged(nameof(ReportCode));
                OnPropertyChanged(nameof(IsIcmalTab));
                OnPropertyChanged(nameof(IsKapakTab));
                LoadLines();
            }
        }

        public bool IsIcmalTab
        {
            get { return string.Equals(ReportCode, CoverReportCodes.Icmal, StringComparison.OrdinalIgnoreCase); }
            set { if (value) ReportCode = CoverReportCodes.Icmal; }
        }

        public bool IsKapakTab
        {
            get { return string.Equals(ReportCode, CoverReportCodes.Kapak, StringComparison.OrdinalIgnoreCase); }
            set { if (value) ReportCode = CoverReportCodes.Kapak; }
        }

        string _statusText;
        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        public CoverTemplatePM(IContainerExtension container)
            : base(container)
        {
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3801, "CoverTplRefreshCommand", Text("Yenile"), p => LoadLines(), null);
            CmdList.AddCmd(3802, "CoverTplNewCommand", Text("Yeni satır"), p => NewRow(), null);
            CmdList.AddCmd(3803, "CoverTplUpCommand", Text("Yukarı"), p => Move(-1), null);
            CmdList.AddCmd(3804, "CoverTplDownCommand", Text("Aşağı"), p => Move(1), null);
            CmdList.AddCmd(3805, "CoverTplDisableCommand", Text("Kullanım dışı"), p => ToggleInUse(false), null);
            CmdList.AddCmd(3806, "CoverTplEnableCommand", Text("Kullanıma al"), p => ToggleInUse(true), null);
            CmdList.AddCmd(3807, "CoverTplDeleteCommand", Text("Sil"), p => DeleteRow(), null);
            CmdList.AddCmd(3808, "CoverTplSaveCommand", Text("Kaydet"), p => Save(), null);
            CmdList.AddCmd(3809, "CoverTplResetCommand", Text("Varsayılana dön"), p => ResetDefault(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = Text("Kapak satır şablonu");
            FCtrl<LiveGridControl>(GridName)?.Restore_Layout();
            LoadLines();
        }

        void LoadLines()
        {
            if (!CoverTemplateStore.TableExists())
            {
                StatusText = CoverTemplateStore.MissingTableMessage();
                _lines = EmptyTable();
                _dirty = false;
                OnPropertyChanged(nameof(LinesView));
                RefreshGrid(GridName);
                return;
            }

            string ensure = CoverTemplateSeed.Ensure(BudgetDb.CompanyId, ReportCode);
            if (ensure != null)
            {
                Warn(ensure);
                StatusText = ensure;
            }

            List<CoverTemplateLine> list = CoverTemplateStore.Load(BudgetDb.CompanyId, ReportCode, onlyInUse: false);
            DataTable table = EmptyTable();
            foreach (CoverTemplateLine line in list)
            {
                DataRow row = table.NewRow();
                WriteRow(row, line);
                table.Rows.Add(row);
            }
            table.AcceptChanges();
            _lines = table;
            _dirty = false;
            OnPropertyChanged(nameof(LinesView));
            RefreshGrid(GridName);
            StatusText = string.Format(Text("{0} satır ({1})"), list.Count, ReportCode);
        }

        static DataTable EmptyTable()
        {
            DataTable table = new DataTable("CoverTemplate");
            table.Columns.Add("RecId", typeof(int));
            table.Columns.Add("SortOrder", typeof(int));
            table.Columns.Add("LineCode", typeof(string));
            table.Columns.Add("Label", typeof(string));
            table.Columns.Add("Section", typeof(string));
            table.Columns.Add("Kind", typeof(string));
            table.Columns.Add("Format", typeof(string));
            table.Columns.Add("SourceKind", typeof(string));
            table.Columns.Add("GroupCodes", typeof(string));
            table.Columns.Add("BudgetSide", typeof(string));
            table.Columns.Add("Role", typeof(string));
            table.Columns.Add("Formula", typeof(string));
            table.Columns.Add("YearFormula", typeof(string));
            table.Columns.Add("YearRule", typeof(string));
            table.Columns.Add("InUse", typeof(bool));
            return table;
        }

        static void WriteRow(DataRow row, CoverTemplateLine line)
        {
            row["RecId"] = line.RecId;
            row["SortOrder"] = line.SortOrder;
            row["LineCode"] = line.LineCode;
            row["Label"] = line.Label;
            row["Section"] = line.Section;
            row["Kind"] = line.Kind;
            row["Format"] = line.Format;
            row["SourceKind"] = line.SourceKind;
            row["GroupCodes"] = line.GroupCodes ?? string.Empty;
            row["BudgetSide"] = line.BudgetSide;
            row["Role"] = line.Role;
            row["Formula"] = line.Formula ?? string.Empty;
            row["YearFormula"] = line.YearFormula ?? string.Empty;
            row["YearRule"] = line.YearRule;
            row["InUse"] = line.InUse;
        }

        List<CoverTemplateLine> FromTable()
        {
            List<CoverTemplateLine> list = new List<CoverTemplateLine>();
            foreach (DataRow row in LiveRows(_lines))
            {
                list.Add(new CoverTemplateLine
                {
                    RecId = ToInt(row["RecId"]),
                    CompanyId = BudgetDb.CompanyId,
                    ReportCode = ReportCode,
                    LineCode = BudgetDb.Str(row["LineCode"]).Trim(),
                    Label = BudgetDb.Str(row["Label"]).Trim(),
                    SortOrder = ToInt(row["SortOrder"]),
                    Section = BudgetDb.Str(row["Section"]).Trim(),
                    Kind = BudgetDb.Str(row["Kind"]).Trim(),
                    Format = BudgetDb.Str(row["Format"]).Trim(),
                    SourceKind = BudgetDb.Str(row["SourceKind"]).Trim(),
                    GroupCodes = BudgetDb.Str(row["GroupCodes"]).Trim(),
                    BudgetSide = BudgetDb.Str(row["BudgetSide"]).Trim(),
                    Role = BudgetDb.Str(row["Role"]).Trim(),
                    Formula = BudgetDb.Str(row["Formula"]).Trim(),
                    YearFormula = BudgetDb.Str(row["YearFormula"]).Trim(),
                    YearRule = BudgetDb.Str(row["YearRule"]).Trim(),
                    InUse = ToInt(row["InUse"]) != 0 || (row["InUse"] is bool b && b)
                });
            }
            return list;
        }

        void NewRow()
        {
            if (_lines == null)
                return;
            FCtrl<LiveGridControl>(GridName)?.View?.CommitEditing();
            int next = LiveRows(_lines).Select(r => ToInt(r["SortOrder"])).DefaultIfEmpty(0).Max() + 10;
            DataRow row = _lines.NewRow();
            row["RecId"] = 0;
            row["SortOrder"] = next;
            row["LineCode"] = "YENI" + next;
            row["Label"] = Text("Yeni satır");
            row["Section"] = CoverSections.Gelir;
            row["Kind"] = CoverTemplateKinds.Detail;
            row["Format"] = CoverFormats.Money;
            row["SourceKind"] = CoverSourceKinds.GroupList;
            row["GroupCodes"] = string.Empty;
            row["BudgetSide"] = ReportCode == CoverReportCodes.Kapak ? CoverBudgetSides.HerIkisi : CoverBudgetSides.RevenueBudgetComparesi;
            row["Role"] = CoverRoles.Yok;
            row["Formula"] = string.Empty;
            row["YearFormula"] = string.Empty;
            row["YearRule"] = CoverYearRules.Sum;
            row["InUse"] = true;
            _lines.Rows.Add(row);
            _dirty = true;
            RefreshGrid(GridName);
        }

        void Move(int delta)
        {
            DataRow row = CurrentGridRow(GridName);
            if (row == null || _lines == null)
                return;
            FCtrl<LiveGridControl>(GridName)?.View?.CommitEditing();
            List<DataRow> ordered = LiveRows(_lines).OrderBy(r => ToInt(r["SortOrder"])).ThenBy(r => BudgetDb.Str(r["LineCode"])).ToList();
            int index = ordered.IndexOf(row);
            int swap = index + delta;
            if (index < 0 || swap < 0 || swap >= ordered.Count)
                return;
            int a = ToInt(ordered[index]["SortOrder"]);
            int b = ToInt(ordered[swap]["SortOrder"]);
            ordered[index]["SortOrder"] = b;
            ordered[swap]["SortOrder"] = a;
            _dirty = true;
            RefreshGrid(GridName);
        }

        void ToggleInUse(bool inUse)
        {
            DataRow row = CurrentGridRow(GridName);
            if (row == null)
                return;
            row["InUse"] = inUse;
            _dirty = true;
            RefreshGrid(GridName);
        }

        void DeleteRow()
        {
            DataRow row = CurrentGridRow(GridName);
            if (row == null)
                return;
            if (!Confirm(Text("Satır silinsin mi?") + " " + BudgetDb.Str(row["LineCode"])))
                return;
            row.Delete();
            _dirty = true;
            RefreshGrid(GridName);
        }

        void Save()
        {
            if (_lines == null)
                return;
            FCtrl<LiveGridControl>(GridName)?.View?.CommitEditing();
            List<CoverTemplateLine> list = FromTable();
            string error = CoverTemplateStore.ValidateSet(list);
            if (error != null)
            {
                Warn(error);
                StatusText = error;
                return;
            }
            error = CoverTemplateStore.ReplaceAll(BudgetDb.CompanyId, ReportCode, list);
            if (error != null)
            {
                Warn(error);
                StatusText = error;
                return;
            }
            Info(Text("Şablon kaydedildi"));
            LoadLines();
        }

        void ResetDefault()
        {
            if (!Confirm(Text("Açık sekmenin satırları varsayılan şablona döner. Devam edilsin mi?")))
                return;
            string error = CoverTemplateSeed.Reset(BudgetDb.CompanyId, ReportCode);
            if (error != null)
            {
                Warn(error);
                return;
            }
            Info(Text("Varsayılan şablon yazıldı"));
            LoadLines();
        }
    }
}
