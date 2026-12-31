using DevExpress.XtraGrid.Views.Grid;
using MirDB;

namespace Server.Views
{
    internal interface IUserDatabaseView
    {
        void BindUsers(Session session);
    }

    internal static class UserGridExtensions
    {
        public static void BindUsers<T>(this GridView grid, Session session) where T : DBObject, new()
        {
            grid.OptionsSelection.MultiSelect = true;
            grid.OptionsSelection.MultiSelectMode = GridMultiSelectMode.CellSelect;
            grid.OptionsBehavior.Editable = session.Mode.HasFlag(SessionMode.Users);
            grid.GridControl.DataSource = session.GetCollection<T>().Binding;
        }
    }
}
