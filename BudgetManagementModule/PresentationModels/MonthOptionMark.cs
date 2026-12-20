using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using DevExpress.Xpf.Editors;
using Sentez.Common;
using Sentez.Common.Report;
using Sentez.Data.MetaData;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Ay çoklu seçimini ComboBoxEdit üzerine yazar. Seçenek verisi ekranda kalır.</summary>
    static class MonthOptionMark
    {
        static readonly DependencyProperty WatchProperty = DependencyProperty.RegisterAttached(
            "MonthWatch",
            typeof(bool),
            typeof(MonthOptionMark),
            new PropertyMetadata(false));

        /// <summary>Seçenek ızgarası yerleşince ay veya değer kutusunu işaretler. Kutu henüz yoksa birkaç kez yeniden dener.</summary>
        public static void Push(DependencyObject root, object data, IList selected)
        {
            Push(root, data, selected, 0);
        }

        static void Push(DependencyObject root, object data, IList selected, int attempt)
        {
            if (root == null || data == null || selected == null)
                return;
            bool found = Apply(root, data, selected);
            if (!found && attempt < 4)
                root.Dispatcher.BeginInvoke(new Action(() => Push(root, data, selected, attempt + 1)), DispatcherPriority.ApplicationIdle);
        }

        public static void Later(DependencyObject root, Action action)
        {
            if (root == null || action == null)
                return;
            root.Dispatcher.BeginInvoke(action, DispatcherPriority.ContextIdle);
        }

        public static bool Apply(DependencyObject node, object data, IList all)
        {
            if (node == null)
                return false;
            bool found = false;
            int count = VisualTreeHelper.GetChildrenCount(node);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(node, i);
                FrameworkElement editor = child as FrameworkElement;
                if (editor != null
                    && ReferenceEquals(editor.DataContext, data)
                    && editor is ComboBoxEdit)
                {
                    found = true;
                    DependencyProperty index = FindProperty(editor.GetType(), "SelectedIndexProperty");
                    if (index != null)
                        BindingOperations.ClearBinding(editor, index);
                    PropertyInfo editValue = editor.GetType().GetProperty("EditValue");
                    try
                    {
                        editValue?.SetValue(editor, all);
                    }
                    catch (Exception)
                    {
                        // Editör bu değeri kabul etmezse kutudaki mevcut seçim durur.
                    }
                }
                if (Apply(child, data, all))
                    found = true;
            }
            return found;
        }

        /// <summary>Çoklu seçim kutusunun işaretini seçenek satırına hemen yazar. Ekran seçenek değişince yenilenir.</summary>
        public static void Watch(DependencyObject root)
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
                ComboBoxEdit combo = child as ComboBoxEdit;
                RepOps ops = combo?.DataContext as RepOps;
                if (combo != null && ops != null && ops.ControlType == EditorType.CheckedComboBox)
                    Hook(combo);
                Watch(child);
            }
        }

        static void Hook(ComboBoxEdit combo)
        {
            if (true.Equals(combo.GetValue(WatchProperty)))
                return;
            combo.SetValue(WatchProperty, true);
            combo.EditValueChanged += Combo_EditValueChanged;
        }

        static void Combo_EditValueChanged(object sender, EditValueChangedEventArgs e)
        {
            ComboBoxEdit combo = sender as ComboBoxEdit;
            RepOps ops = combo?.DataContext as RepOps;
            if (combo == null || ops == null)
                return;
            BindingExpression binding = combo.GetBindingExpression(BaseEdit.EditValueProperty);
            binding?.UpdateSource();
            object edit = combo.EditValue;
            if (Same(ops.selectedItem, edit))
                return;
            ops.selectedItem = Copy(edit);
        }

        static object Copy(object value)
        {
            IList list = value as IList;
            if (list == null || value is string)
                return value;
            List<object> copy = new List<object>();
            foreach (object item in list)
                copy.Add(item);
            return copy;
        }

        static bool Same(object left, object right)
        {
            return string.Equals(Stamp(left), Stamp(right), StringComparison.Ordinal);
        }

        static string Stamp(object selected)
        {
            if (selected == null)
                return string.Empty;
            if (selected is string text)
                return text;
            IList list = selected as IList;
            if (list == null)
                return ItemKey(selected);
            List<string> keys = new List<string>();
            foreach (object item in list)
                keys.Add(ItemKey(item));
            keys.Sort(StringComparer.Ordinal);
            return string.Join(",", keys);
        }

        static string ItemKey(object item)
        {
            if (item == null)
                return string.Empty;
            if (item is ObjPair pair)
                return Convert.ToString(pair.Value, CultureInfo.InvariantCulture) ?? string.Empty;
            return Convert.ToString(item, CultureInfo.InvariantCulture) ?? string.Empty;
        }

        static DependencyProperty FindProperty(Type type, string fieldName)
        {
            while (type != null)
            {
                FieldInfo field = type.GetField(fieldName, BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly);
                if (field != null)
                    return field.GetValue(null) as DependencyProperty;
                type = type.BaseType;
            }
            return null;
        }
    }
}
