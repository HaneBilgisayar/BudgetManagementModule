using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using ClosedXML.Excel;
using DevExpress.Data;
using DevExpress.Data.Filtering;
using DevExpress.Data.Filtering.Helpers;
using DevExpress.Xpf.Core.ConditionalFormatting;
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>
    /// Gelir ve gider hesap kartları: bütçe grup kodu ve etiket kodu satırda açılır listeden değişir.
    /// Kolon süzgeci kimlik yerine kod ve ad kolonlarını listeler. İki ekran da bu sınıfı kullanır.
    /// </summary>

    public sealed class AccountFilterChoice : INotifyPropertyChanged
    {
        readonly int _id;
        readonly string _code;
        readonly string _name;
        bool _isChecked;

        public AccountFilterChoice(int id, string code, string name)
        {
            _id = id;
            _code = code ?? "";
            _name = name ?? "";
        }

        public int Id { get { return _id; } }
        public string Code { get { return _code; } }
        public string Name { get { return _name; } }

        public string Label
        {
            get
            {
                if (string.IsNullOrWhiteSpace(_name))
                    return _code;
                if (string.IsNullOrWhiteSpace(_code))
                    return _name;
                return _code + "  " + _name;
            }
        }

        public bool IsChecked
        {
            get { return _isChecked; }
            set
            {
                if (_isChecked == value)
                    return;
                _isChecked = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChecked)));
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
    }
}
