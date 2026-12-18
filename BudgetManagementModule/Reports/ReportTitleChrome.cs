using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace BudgetManagementModule.Reports
{
    /// <summary>
    /// Rapor penceresindeki ad, SentezLive başlığı gibi beyaz yazı ve mavi banttır.
    /// Live formunda ad etiketi renk vermez; yazı gri zeminde koyu kalır.
    /// </summary>
    static class ReportTitleChrome
    {
        static readonly SolidColorBrush Band = Freeze(Color.FromRgb(0x01, 0x73, 0xC7));
        static readonly SolidColorBrush Ink = Freeze(Colors.White);

        public static void Apply(string title)
        {
            if (string.IsNullOrWhiteSpace(title) || Application.Current == null)
                return;
            Dispatcher dispatcher = Application.Current.Dispatcher;
            dispatcher.BeginInvoke(new Action(() => Paint(title, 0)), DispatcherPriority.Loaded);
        }

        static void Paint(string title, int attempt)
        {
            bool found = false;
            if (Application.Current != null)
            {
                foreach (Window window in Application.Current.Windows)
                    found |= PaintTree(window, title);
            }
            if (!found && attempt < 4 && Application.Current != null)
                Application.Current.Dispatcher.BeginInvoke(new Action(() => Paint(title, attempt + 1)), DispatcherPriority.ApplicationIdle);
        }

        static bool PaintTree(DependencyObject node, string title)
        {
            if (node == null)
                return false;
            bool found = false;
            if (node is FrameworkElement element && IsTitle(element, title))
            {
                PaintLabel(element);
                found = true;
            }
            int count;
            try
            {
                count = VisualTreeHelper.GetChildrenCount(node);
            }
            catch (InvalidOperationException)
            {
                return found;
            }
            for (int index = 0; index < count; index++)
                found |= PaintTree(VisualTreeHelper.GetChild(node, index), title);
            return found;
        }

        static bool IsTitle(FrameworkElement element, string title)
        {
            string name = element.Name ?? "";
            if (name != "FormNameLabel" && name != "ReportNameLabel")
                return false;
            ContentControl content = element as ContentControl;
            return content != null && string.Equals(content.Content as string, title, StringComparison.CurrentCulture);
        }

        static void PaintLabel(FrameworkElement label)
        {
            Control control = label as Control;
            if (control != null)
                control.Foreground = Ink;
            DependencyObject parent = VisualTreeHelper.GetParent(label);
            while (parent != null && !(parent is Panel))
                parent = VisualTreeHelper.GetParent(parent);
            Panel band = parent as Panel;
            if (band != null)
                band.Background = Band;
            int count;
            try
            {
                count = VisualTreeHelper.GetChildrenCount(label);
            }
            catch (InvalidOperationException)
            {
                return;
            }
            for (int index = 0; index < count; index++)
                PaintInk(VisualTreeHelper.GetChild(label, index));
        }

        static void PaintInk(DependencyObject node)
        {
            if (node == null)
                return;
            TextBlock text = node as TextBlock;
            if (text != null)
                text.Foreground = Ink;
            Control control = node as Control;
            if (control != null)
                control.Foreground = Ink;
            int count;
            try
            {
                count = VisualTreeHelper.GetChildrenCount(node);
            }
            catch (InvalidOperationException)
            {
                return;
            }
            for (int index = 0; index < count; index++)
                PaintInk(VisualTreeHelper.GetChild(node, index));
        }

        static SolidColorBrush Freeze(Color color)
        {
            SolidColorBrush brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }
}
