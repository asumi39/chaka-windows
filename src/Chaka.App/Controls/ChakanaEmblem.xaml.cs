using Chaka.App.Theme;
using Chaka.CoreClient;
using Microsoft.UI.Xaml.Controls;

namespace Chaka.App.Controls;

public sealed partial class ChakanaEmblem : UserControl
{
    public ChakanaEmblem()
    {
        InitializeComponent();
        SetTrayState(ProtocolV1.TrayOff);
    }

    public void SetTrayState(string trayState)
    {
        OuterCross.Fill = ChakaColors.Brush(ChakaColors.TrayStateColor(trayState));
    }
}
