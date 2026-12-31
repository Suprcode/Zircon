using Library.SystemModels;
using MirDB;
using Server.DBModels;

namespace Server.Views
{
    public partial class UserDropView : DevExpress.XtraEditors.XtraForm, IUserDatabaseView
    {
        public UserDropView()
        {
            InitializeComponent();
        }

        void IUserDatabaseView.BindUsers(Session session)
        {
            UserDropGridView.BindUsers<UserDrop>(session);

            AccountLookUpEdit.DataSource = session.GetCollection<AccountInfo>().Binding;
            ItemLookUpEdit.DataSource = session.GetCollection<ItemInfo>().Binding;
        }
    }
}
