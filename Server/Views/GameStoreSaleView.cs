using Library.SystemModels;
using MirDB;
using Server.DBModels;

namespace Server.Views
{
    public partial class GameStoreSaleView : DevExpress.XtraEditors.XtraForm, IUserDatabaseView
    {
        public GameStoreSaleView()
        {
            InitializeComponent();
        }

        void IUserDatabaseView.BindUsers(Session session)
        {
            GameStoreSaleGridView.BindUsers<GameStoreSale>(session);
            AccountLookUpEdit.DataSource = session.GetCollection<AccountInfo>().Binding;
            ItemLookUpEdit.DataSource = session.GetCollection<ItemInfo>().Binding;
        }
    }
}
