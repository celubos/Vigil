using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Vigil.Views;

public partial class DiscordPicture : UserControl
{
    public DiscordPicture() => InitializeComponent();

    internal void Show(int number)
    {
        for (int i = 0; i < All.Children.Count; i++) All.Children[i].Visibility = i == number ? Visibility.Visible : Visibility.Collapsed;
        Visibility = number < All.Children.Count ? Visibility.Visible : Visibility.Collapsed;
        if (Visibility == Visibility.Visible) AutomationProperties.SetName(this, AutomationProperties.GetName(All.Children[number]));
    }
}
