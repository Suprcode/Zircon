using MirDB;
using Server.DBModels;

namespace Server.Views
{
    public partial class UserMailView : DevExpress.XtraEditors.XtraForm, IUserDatabaseView
    {
        public UserMailView()
        {
            InitializeComponent();
        }

        void IUserDatabaseView.BindUsers(Session session)
        {
            UserDropGridView.BindUsers<MailInfo>(session);
        }
    }
}
