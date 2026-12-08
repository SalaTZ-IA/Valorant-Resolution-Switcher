using System.Windows;

namespace ResolucaoValorant;

public partial class CloseConfirmationWindow : Window
{
    public CloseConfirmationWindow()
    {
        InitializeComponent();
    }

    private void KeepInTray_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void Exit_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
