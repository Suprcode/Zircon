using MirDB;
using Server.DBModels;

namespace Server.Views
{
    public partial class UserConquestStatsView : DevExpress.XtraEditors.XtraForm, IUserDatabaseView
    {
        public UserConquestStatsView()
        {
            InitializeComponent();
        }

        void IUserDatabaseView.BindUsers(Session session)
        {
            UserDropGridView.BindUsers<UserConquestStats>(session);
        }
    }
}
