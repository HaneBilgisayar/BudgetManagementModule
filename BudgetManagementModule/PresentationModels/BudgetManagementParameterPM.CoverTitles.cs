using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using Sentez.Common.Commands;
using Sentez.Common.InformationMessages;
using Sentez.Common.PresentationModels;
using Sentez.Common.Utilities;
using Sentez.Localization;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Windows.Controls;
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;

namespace BudgetManagementModule.PresentationModels
{
    public partial class BudgetManagementParameterPM : PMDesktop
    {
        void WireTitlePage(string gridName, string page, byte side)
        {
            LiveGridControl grid = FCtrl(gridName) as LiveGridControl;
            TableView view = grid == null ? null : grid.View as TableView;
            if (view == null)
                return;
            grid.Tag = page + "|" + side.ToString(System.Globalization.CultureInfo.InvariantCulture);
            view.InitNewRow -= OnTitleNewRow;
            view.InitNewRow += OnTitleNewRow;
        }

        void OnTitleNewRow(object sender, InitNewRowEventArgs e)
        {
            TableView view = sender as TableView;
            LiveGridControl grid = view == null ? null : view.DataControl as LiveGridControl;
            string tag = grid == null ? null : grid.Tag as string;
            if (grid == null || string.IsNullOrEmpty(tag))
                return;
            string[] parts = tag.Split('|');
            byte side;
            if (parts.Length != 2 || !byte.TryParse(parts[1], out side))
                return;
            grid.SetCellValue(e.RowHandle, "Page", parts[0]);
            grid.SetCellValue(e.RowHandle, "Side", side);
            grid.SetCellValue(e.RowHandle, "InUse", true);
        }

        void LoadCoverTitles()
        {
            string error;
            _coverTitles = CoverRowTitle.Table(CoverRowTitle.Load(TitleCompanyId(), out error));
            if (!string.IsNullOrEmpty(error))
                SysMng.ActWndMng.ShowMsg(error, ConstantStr.Warning);
            EnsureCoverPages();
            _coverTitles.ColumnChanged += OnTitleColumnChanged;
            BindTitleViews();
            RefreshCoverFieldLookups();
        }

        void EnsureCoverPages()
        {
            if (_coverTitles == null)
                return;
            foreach (CoverRowXml.Row line in CoverRowXml.Catalog())
            {
                if (line == null || string.IsNullOrWhiteSpace(line.Code))
                    continue;
                string page = CoverRowTitle.PageOf(line.Code);
                if (page == "Gider")
                    continue;
                EnsureTitle(line.Code, line.Name, page, page == "Gelir" ? BudgetManagementConsts.CDTypeIncome : BudgetManagementConsts.CDTypeExpense);
            }
            foreach (DataRow row in CurrentRows(_coverTitles))
            {
                string page = CoverRowTitle.PageOf(Cell(row, "Code"));
                row["Page"] = page;
                if (page == "Gelir")
                    row["Side"] = BudgetManagementConsts.CDTypeIncome;
            }
        }

        void EnsureTitle(string code, string title, string page, byte side)
        {
            foreach (DataRow row in CurrentRows(_coverTitles))
            {
                if (string.Equals(Cell(row, "Code"), code, StringComparison.OrdinalIgnoreCase))
                    return;
            }
            DataRow data = _coverTitles.NewRow();
            data["Code"] = code;
            data["Title"] = title ?? "";
            data["Page"] = page;
            data["Side"] = side;
            data["InUse"] = true;
            data["SortOrder"] = (_coverTitles.Rows.Count + 1) * 10;
            _coverTitles.Rows.Add(data);
        }

        void BindTitleViews()
        {
            CoverTitleExpenseView = FilterTitles("Gider");
            CoverTitleIncomeView = FilterTitles("Gelir");
            CoverTitleHeadingView = FilterTitles("Baslik");
            OnPropertyChanged(nameof(CoverTitleExpenseView));
            OnPropertyChanged(nameof(CoverTitleIncomeView));
            OnPropertyChanged(nameof(CoverTitleHeadingView));
        }

        bool _titlePageLock;

        void OnTitleColumnChanged(object sender, DataColumnChangeEventArgs e)
        {
            if (_titlePageLock || e == null || e.Column == null || e.Column.ColumnName != "Code")
                return;
            string code = Cell(e.Row, "Code");
            if (code.Length == 0)
                return;
            string page = CoverRowTitle.PageOf(code);
            _titlePageLock = true;
            e.Row["Page"] = page;
            if (page == "Gelir")
                e.Row["Side"] = BudgetManagementConsts.CDTypeIncome;
            _titlePageLock = false;
        }

        void BindTotalTitles()
        {
            CoverTitleTotalView = _formulas == null ? null : new DataView(_formulas) { Sort = "SortOrder, Code" };
            OnPropertyChanged(nameof(CoverTitleTotalView));
        }

        DataView FilterTitles(string page)
        {
            if (_coverTitles == null)
                return null;
            return new DataView(_coverTitles)
            {
                RowFilter = "Page = '" + page + "'",
                Sort = "SortOrder, Code"
            };
        }

        bool StoreCoverTitles()
        {
            string error = CoverRowTitle.Save(TitleCompanyId(), BudgetDb.UserId, TitleWorkplaceId(), _coverTitles);
            if (!string.IsNullOrEmpty(error))
            {
                SysMng.ActWndMng.ShowMsg(error, ConstantStr.Warning);
                return false;
            }
            LoadCoverTitles();
            BudgetLookups.RefreshMainGroups(Lists);
            if (ActiveSession?.LookupList != null)
                BudgetLookups.RefreshMainGroups(ActiveSession.LookupList);
            return true;
        }

        int TitleCompanyId()
        {
            return ParameterCompanyId ?? BudgetDb.CompanyId;
        }

        int TitleWorkplaceId()
        {
            return ActiveSession?.Workplace?.RecId ?? 0;
        }

        long CoverTitleId(string code)
        {
            if (_coverTitles == null)
                return 0;
            foreach (DataRow row in CurrentRows(_coverTitles))
            {
                if (!string.Equals(Cell(row, "Code"), code, StringComparison.OrdinalIgnoreCase))
                    continue;
                long id;
                if (long.TryParse(Cell(row, "RecId"), out id))
                    return id;
            }
            return 0;
        }

        string CoverTitleText(string code)
        {
            if (_coverTitles == null)
                return "";
            foreach (DataRow row in CurrentRows(_coverTitles))
            {
                if (string.Equals(Cell(row, "Code"), code, StringComparison.OrdinalIgnoreCase))
                    return Cell(row, "Title");
            }
            return "";
        }

        HashSet<string> CoverTitleCodes()
        {
            HashSet<string> codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (_coverTitles == null)
                return codes;
            foreach (DataRow row in CurrentRows(_coverTitles))
            {
                string code = Cell(row, "Code");
                if (code.Length > 0)
                    codes.Add(code);
            }
            return codes;
        }
    }
}
