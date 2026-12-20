using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using ClosedXML.Excel;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;
using Sentez.Common.Report;


namespace BudgetManagementModule.PresentationModels
{
    public partial class WashKgChartPM : BudgetPMBase
    {
        static List<WashTableRow> BuildTable(List<WashGroup> groups)
        {
            var rows = new List<WashTableRow>();
            if (groups == null || groups.Count == 0)
                return rows;
            int series = 0;
            foreach (WashGroup group in groups)
                series = Math.Max(series, group.Bars == null ? 0 : group.Bars.Count);
            for (int index = 0; index < series; index++)
            {
                WashBar sample = null;
                foreach (WashGroup group in groups)
                {
                    if (group.Bars != null && index < group.Bars.Count)
                    {
                        sample = group.Bars[index];
                        break;
                    }
                }
                if (sample == null)
                    continue;
                var row = new WashTableRow { Caption = sample.Caption, Brush = sample.Brush };
                foreach (WashGroup group in groups)
                {
                    WashBar bar = group.Bars != null && index < group.Bars.Count ? group.Bars[index] : null;
                    row.Cells.Add(new WashTableCell
                    {
                        Text = bar == null ? "" : bar.TableText,
                        Brush = bar == null ? sample.Brush : bar.Brush
                    });
                }
                rows.Add(row);
            }
            return rows;
        }

        WashGroup BuildGroup(string title, int year, int compare, int[] months)
        {
            if (_profit && _page != PageGroup)
                return BuildProfitGroup(title, year, compare, months);
            ValueSelection choice = _choice ?? ValueSelection.Reels();
            decimal selBudget = Aggregate(_budget, _wBudget, months);
            decimal selReel = Aggregate(_actual, _wActual, months);
            decimal cmpBudget = Aggregate(_budgetPrior, _wBudgetPrior, months);
            decimal cmpReel = Aggregate(_actualPrior, _wActualPrior, months);
            string left = year.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string right = compare.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var bars = new List<WashBar>();
            if (choice.SelBudget)
                bars.Add(Bar(left + " Bütçe", selBudget, BudgetBrush));
            if (choice.SelReel)
                bars.Add(Bar(left + " Reel", selReel, ReelBrush));
            if (ShowDiff && choice.SelBudget && choice.SelReel)
                bars.Add(GapBar(left + " Fark", selReel, selBudget));
            if (choice.CmpBudget)
                bars.Add(Bar(right + " Bütçe", cmpBudget, CompareBudgetBrush));
            if (choice.CmpReel)
                bars.Add(Bar(right + " Reel", cmpReel, CompareReelBrush));
            if (ShowDiff && choice.CmpBudget && choice.CmpReel)
                bars.Add(GapBar(right + " Fark", cmpReel, cmpBudget));
            if (ShowDiff && choice.CrossYear)
            {
                decimal current = choice.SelBudget ? selBudget : selReel;
                decimal basis = choice.CmpBudget ? cmpBudget : cmpReel;
                bars.Add(GapBar("Fark", current, basis));
            }
            return new WashGroup { Title = title, Bars = bars };
        }

        void UseProfit(int kind)
        {
            if (!_profit)
                return;
            if (kind < 0 || kind > 2)
                kind = 0;
            bool leaveGroup = _page == PageGroup;
            if (!leaveGroup && _profitKind == kind)
                return;
            _profitKind = kind;
            if (leaveGroup)
                _page = PageKg;
            OnPropertyChanged(nameof(IsKarPage));
            OnPropertyChanged(nameof(IsAmortPage));
            OnPropertyChanged(nameof(IsEbitdaPage));
            OnPropertyChanged(nameof(IsGroupPage));
            OnPropertyChanged(nameof(ChartTitle));
            OnPropertyChanged(nameof(ChartSubtitle));
            PmTitle = Text(ChartTitle);
            if (!_ready)
                return;
            if (leaveGroup)
                Load(true);
            else
                Present();
        }

        WashGroup BuildProfitGroup(string title, int year, int compare, int[] months)
        {
            ValueSelection choice = _choice ?? ValueSelection.Reels();
            decimal[] budget = _profitKind == 2 ? _eBudget : _profitKind == 1 ? _wBudget : _budget;
            decimal[] actual = _profitKind == 2 ? _eActual : _profitKind == 1 ? _wActual : _actual;
            decimal[] budgetPrior = _profitKind == 2 ? _eBudgetPrior : _profitKind == 1 ? _wBudgetPrior : _budgetPrior;
            decimal[] actualPrior = _profitKind == 2 ? _eActualPrior : _profitKind == 1 ? _wActualPrior : _actualPrior;
            decimal selBudget = Sum(budget, months);
            decimal selReel = Sum(actual, months);
            decimal cmpBudget = Sum(budgetPrior, months);
            decimal cmpReel = Sum(actualPrior, months);
            string left = year.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string right = compare.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var bars = new List<WashBar>();
            if (choice.SelBudget)
                bars.Add(Bar(left + " Bütçe", selBudget, BudgetBrush));
            if (choice.SelReel)
                bars.Add(Bar(left + " Reel", selReel, ReelBrush));
            if (ShowDiff && choice.SelBudget && choice.SelReel)
                bars.Add(GapBar(left + " Fark", selReel, selBudget));
            if (choice.CmpBudget)
                bars.Add(Bar(right + " Bütçe", cmpBudget, CompareBudgetBrush));
            if (choice.CmpReel)
                bars.Add(Bar(right + " Reel", cmpReel, CompareReelBrush));
            if (ShowDiff && choice.CmpBudget && choice.CmpReel)
                bars.Add(GapBar(right + " Fark", cmpReel, cmpBudget));
            if (ShowDiff && choice.CrossYear)
            {
                decimal current = choice.SelBudget ? selBudget : selReel;
                decimal basis = choice.CmpBudget ? cmpBudget : cmpReel;
                bars.Add(GapBar("Fark", current, basis));
            }
            return new WashGroup { Title = title, Bars = bars };
        }

        WashBar GapBar(string caption, decimal current, decimal basis)
        {
            decimal gap = current - basis;
            WashBar bar = Bar(caption, gap, gap < 0m ? GapDownBrush : GapBrush);
            if (ShowRate && basis != 0m)
            {
                string rate = ((gap / basis) * 100m).ToString("N1", BudgetManagementConsts.Turkish) + "%";
                bar.ValueText += "\n" + rate;
                bar.TableText += "  " + rate;
            }
            return bar;
        }

        WashBar Bar(string caption, decimal value, Brush brush)
        {
            string text = Amount(value);
            string line1;
            string line2;
            SplitCaption(caption, out line1, out line2);
            return new WashBar
            {
                Caption = caption,
                NameLine1 = line1,
                NameLine2 = line2,
                Value = value,
                ValueText = text,
                TableText = text,
                CompactText = Compact(value),
                Tip = caption + "  " + text,
                Brush = brush,
                LabelBrush = Brushes.Black
            };
        }

        static void Meter(List<WashBar> bars)
        {
            double top = 0d;
            foreach (WashBar bar in bars)
                top = Math.Max(top, Math.Abs((double)bar.Value));
            foreach (WashBar bar in bars)
                bar.Share = top <= 0d || bar.Value == 0m ? 0d : Math.Max(8d, MeterMax * Math.Abs((double)bar.Value) / top);
        }
    }
}
