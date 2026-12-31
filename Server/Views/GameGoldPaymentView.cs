using MirDB;
using Server.DBModels;

namespace Server.Views
{
    public partial class GameGoldPaymentView : DevExpress.XtraEditors.XtraForm, IUserDatabaseView
    {
        public GameGoldPaymentView()
        {
            InitializeComponent();
        }

        void IUserDatabaseView.BindUsers(Session session)
        {
            GameGoldPaymentGridView.BindUsers<GameGoldPayment>(session);
            AccountLookUpEdit.DataSource = session.GetCollection<AccountInfo>().Binding;
        }
    }
}
