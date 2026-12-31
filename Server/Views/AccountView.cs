using MirDB;
using Server.DBModels;

namespace Server.Views
{
    public partial class AccountView : DevExpress.XtraEditors.XtraForm, IUserDatabaseView
    {
        public AccountView()
        {
            InitializeComponent();
        }

        void IUserDatabaseView.BindUsers(Session session)
        {
            AccountGridView.BindUsers<AccountInfo>(session);
            AccountLookUpEdit.DataSource = session.GetCollection<AccountInfo>().Binding;
        }
    }
}
