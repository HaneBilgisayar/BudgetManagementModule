using System;
using System.Collections;
using System.Reflection;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Ay çoklu seçimini ComboBoxEdit üzerine yazar. Seçenek verisi ekranda kalır.</summary>
    static class MonthOptionMark
    {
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
                    && editor.GetType().Name == "ComboBoxEdit")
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
                    catch
                    {
                    }
                }
                if (Apply(child, data, all))
                    found = true;
            }
            return found;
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
