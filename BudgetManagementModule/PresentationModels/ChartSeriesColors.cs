using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using BudgetManagementModule.Services;
using Sentez.Common.Commands;
using Sentez.Common.InformationMessages;
using Sentez.Localization;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>
    /// Yıl veri serilerinin bar ve çizgi rengi. Liste Seçeneklerindeki renk kutusuna basınca palet açılır.
    /// </summary>
    public sealed class ChartSeriesColors : INotifyPropertyChanged
    {
        public static ChartSeriesColors Current { get; } = new ChartSeriesColors();

        readonly List<WeakReference<WashKgChartPM>> _charts = new List<WeakReference<WashKgChartPM>>();

        ChartSeriesColors()
        {
            Budget = Freeze(Color.FromRgb(0x1D, 0x4E, 0xD8));
            Reel = Freeze(Color.FromRgb(0x15, 0x80, 0x3D));
            CompareBudget = Freeze(Color.FromRgb(0x6D, 0x28, 0xD9));
            CompareReel = Freeze(Color.FromRgb(0x64, 0x74, 0x8B));
        }

        public Brush Budget { get; private set; }
        public Brush Reel { get; private set; }
        public Brush CompareBudget { get; private set; }
        public Brush CompareReel { get; private set; }

        public event PropertyChangedEventHandler PropertyChanged;

        public static void Watch(WashKgChartPM chart)
        {
            if (chart == null)
                return;
            Current.Remember(chart);
        }

        public void Load(int companyId)
        {
            Apply(YearComparePolicy.SelBudgetKey, Paint("CHART_BUDGET", companyId, Color.FromRgb(0x1D, 0x4E, 0xD8)));
            Apply(YearComparePolicy.SelReelKey, Paint("CHART_REEL", companyId, Color.FromRgb(0x15, 0x80, 0x3D)));
            Apply(YearComparePolicy.CmpBudgetKey, Paint("CHART_CMP_BUDGET", companyId, Color.FromRgb(0x6D, 0x28, 0xD9)));
            Apply(YearComparePolicy.CmpReelKey, Paint("CHART_CMP_REEL", companyId, Color.FromRgb(0x64, 0x74, 0x8B)));
        }

        static Color Paint(string key, int companyId, Color fallback)
        {
            ReportSectionPaint.Section section = ReportSectionPaint.Color(key, companyId);
            Color parsed;
            if (section != null && TryHex(section.Back, out parsed))
                return parsed;
            return fallback;
        }

        static bool TryHex(string text, out Color color)
        {
            color = default;
            string raw = ReportSectionPaint.ColorOf(text);
            if (string.IsNullOrEmpty(raw) || raw.Length != 7)
                return false;
            color = Color.FromRgb(
                Convert.ToByte(raw.Substring(1, 2), 16),
                Convert.ToByte(raw.Substring(3, 2), 16),
                Convert.ToByte(raw.Substring(5, 2), 16));
            return true;
        }

        public Brush BrushOf(string key)
        {
            if (key == YearComparePolicy.SelBudgetKey)
                return Budget;
            if (key == YearComparePolicy.SelReelKey)
                return Reel;
            if (key == YearComparePolicy.CmpBudgetKey)
                return CompareBudget;
            if (key == YearComparePolicy.CmpReelKey)
                return CompareReel;
            return null;
        }

        public void Pick(string key)
        {
            Brush current = BrushOf(key);
            if (current == null)
                return;
            Color color = Source(current);
            using (System.Windows.Forms.ColorDialog dialog = new System.Windows.Forms.ColorDialog())
            {
                dialog.FullOpen = true;
                dialog.AnyColor = true;
                dialog.Color = System.Drawing.Color.FromArgb(color.R, color.G, color.B);
                System.Windows.Forms.IWin32Window owner = ActiveForm();
                System.Windows.Forms.DialogResult result = owner == null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
                if (result != System.Windows.Forms.DialogResult.OK)
                    return;
                Apply(key, Color.FromRgb(dialog.Color.R, dialog.Color.G, dialog.Color.B));
            }
        }

        void Apply(string key, Color color)
        {
            Brush brush = Freeze(color);
            if (key == YearComparePolicy.SelBudgetKey)
                Budget = brush;
            else if (key == YearComparePolicy.SelReelKey)
                Reel = brush;
            else if (key == YearComparePolicy.CmpBudgetKey)
                CompareBudget = brush;
            else if (key == YearComparePolicy.CmpReelKey)
                CompareReel = brush;
            else
                return;
            OnPropertyChanged(PropertyName(key));
            PaintOpenSwatches();
            RepaintCharts();
        }

        void Remember(WashKgChartPM chart)
        {
            for (int i = _charts.Count - 1; i >= 0; i--)
            {
                if (!_charts[i].TryGetTarget(out WashKgChartPM live) || ReferenceEquals(live, chart))
                    _charts.RemoveAt(i);
            }
            _charts.Add(new WeakReference<WashKgChartPM>(chart));
        }

        void RepaintCharts()
        {
            var live = new List<WashKgChartPM>();
            for (int i = _charts.Count - 1; i >= 0; i--)
            {
                if (_charts[i].TryGetTarget(out WashKgChartPM chart))
                    live.Add(chart);
                else
                    _charts.RemoveAt(i);
            }
            string paintError = null;
            foreach (WashKgChartPM chart in live)
            {
                try
                {
                    chart.RepaintSeriesColors();
                }
                catch (Exception ex)
                {
                    if (paintError == null)
                        paintError = ex.GetType().Name + ": " + ex.Message;
                }
            }
            if (paintError != null)
                SysMng.Instance?.ActWndMng?.ShowMsg(SLanguage.GetString("Grafik renkleri yenilenemedi.") + " " + paintError, ConstantStr.Warning);
        }

        void PaintOpenSwatches()
        {
            if (Application.Current == null)
                return;
            foreach (Window window in Application.Current.Windows)
                Paint(window);
        }

        void Paint(DependencyObject root)
        {
            if (root == null)
                return;
            int count;
            try
            {
                count = VisualTreeHelper.GetChildrenCount(root);
            }
            catch (InvalidOperationException)
            {
                return;
            }
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                Button button = child as Button;
                if (button != null)
                {
                    Brush brush = BrushOf(SeriesSwatch.GetKey(button));
                    if (brush != null)
                        button.Background = brush;
                }
                Paint(child);
            }
        }

        static string PropertyName(string key)
        {
            if (key == YearComparePolicy.SelBudgetKey)
                return nameof(Budget);
            if (key == YearComparePolicy.SelReelKey)
                return nameof(Reel);
            if (key == YearComparePolicy.CmpBudgetKey)
                return nameof(CompareBudget);
            return nameof(CompareReel);
        }

        static Color Source(Brush brush)
        {
            SolidColorBrush solid = brush as SolidColorBrush;
            return solid == null ? Colors.SteelBlue : solid.Color;
        }

        static SolidColorBrush Freeze(Color color)
        {
            SolidColorBrush brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        static System.Windows.Forms.IWin32Window ActiveForm()
        {
            Window window = Application.Current == null ? null : Application.Current.MainWindow;
            if (window == null)
                return null;
            IntPtr handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero)
                return null;
            return new FormOwner(handle);
        }

        void OnPropertyChanged([CallerMemberName] string name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        sealed class FormOwner : System.Windows.Forms.IWin32Window
        {
            public IntPtr Handle { get; }

            public FormOwner(IntPtr handle)
            {
                Handle = handle;
            }
        }
    }

    /// <summary>Renk kutusu. Ağaç satırı tıklamayı yutmasın diye basış paleti doğrudan açar.</summary>
    public static class SeriesSwatch
    {
        public static readonly DependencyProperty KeyProperty = DependencyProperty.RegisterAttached(
            "Key",
            typeof(string),
            typeof(SeriesSwatch),
            new PropertyMetadata(null, OnKey));

        public static string GetKey(DependencyObject element)
        {
            return element == null ? null : element.GetValue(KeyProperty) as string;
        }

        public static void SetKey(DependencyObject element, string value)
        {
            element?.SetValue(KeyProperty, value);
        }

        static void OnKey(DependencyObject element, DependencyPropertyChangedEventArgs args)
        {
            Button button = element as Button;
            if (button == null)
                return;
            button.PreviewMouseLeftButtonDown -= Open;
            string key = args.NewValue as string;
            if (string.IsNullOrEmpty(key))
                return;
            button.PreviewMouseLeftButtonDown += Open;
            Brush brush = ChartSeriesColors.Current.BrushOf(key);
            if (brush != null)
                button.Background = brush;
        }

        static void Open(object sender, MouseButtonEventArgs args)
        {
            Button button = sender as Button;
            string key = button == null ? null : GetKey(button);
            if (ChartSeriesColors.Current.BrushOf(key) == null)
                return;
            args.Handled = true;
            button.Dispatcher.BeginInvoke(new Action(() => ChartSeriesColors.Current.Pick(key)), DispatcherPriority.Input);
        }
    }
}
