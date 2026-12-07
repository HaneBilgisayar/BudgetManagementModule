using System;
using Prism.Ioc;
using Sentez.Common.PresentationModels;
using Sentez.Data.BusinessObjects;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Bütçe departman kartı. Liste ekranındaki Yeni ve Değiştir bu kartı açar.</summary>
    public class BudgetDepartmentPM : PMDesktop
    {
        public BudgetDepartmentPM(IContainerExtension container)
            : base(container)
        {
        }

        public override void Init()
        {
            base.Init();
            if (ActiveBO == null)
                return;

            int id = RecordId();
            if (id > 0)
            {
                if (ActiveBO.CurrentRow == null || ActiveBO.CurrentRow.Row == null || Convert.ToInt32(ActiveBO.CurrentRow.Row["RecId"]) != id)
                    ActiveBO.Get(id);
            }
            else if (!ActiveBO.IsNewRecord)
            {
                ActiveBO.NewRecord();
            }
        }

        int RecordId()
        {
            if (_pmParam == null)
                return 0;
            if (_pmParam.itemID > 0)
                return _pmParam.itemID;
            return AsInt(_pmParam.Tag);
        }

        static int AsInt(object value)
        {
            if (value == null || value == DBNull.Value)
                return 0;
            int parsed;
            return int.TryParse(Convert.ToString(value), out parsed) ? parsed : 0;
        }
    }
}
