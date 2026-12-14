using Vending.Mobile.Views;

namespace Vending.Mobile;

public partial class AppShell : Shell
{
    public AppShell()
    {
        InitializeComponent();
        Routing.RegisterRoute("orderdetail", typeof(OrderDetailPage));
        Routing.RegisterRoute("protocol", typeof(ProtocolPage));
        Routing.RegisterRoute("noteedit", typeof(NoteEditPage));
    }
}
