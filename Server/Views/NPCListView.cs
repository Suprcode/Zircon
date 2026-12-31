using MirDB;
using Server.DBModels;
using System;

namespace Server.Views
{
    public partial class NPCListView : DevExpress.XtraEditors.XtraForm, IUserDatabaseView
    {
        public NPCListView()
        {
            InitializeComponent();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);

            SMain.SetUpView(NPCListGridView);
        }

        void IUserDatabaseView.BindUsers(Session session)
        {
            NPCListGridView.BindUsers<GameNPCList>(session);
        }
    }
}
