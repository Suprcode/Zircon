using MirDB;
using Server.DBModels;

namespace Server.Views
{
    public partial class CharacterView : DevExpress.XtraBars.Ribbon.RibbonForm, IUserDatabaseView
    {
        public CharacterView()
        {
            InitializeComponent();
        }

        void IUserDatabaseView.BindUsers(Session session)
        {
            CharacterGridView.BindUsers<CharacterInfo>(session);
            AccountLookUpEdit.DataSource = session.GetCollection<AccountInfo>().Binding;
        }
    }
}
