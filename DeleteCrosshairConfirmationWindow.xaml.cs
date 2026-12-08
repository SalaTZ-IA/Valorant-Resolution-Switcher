using System.Windows;

namespace ResolucaoValorant;

public partial class DeleteCrosshairConfirmationWindow : Window
{
    public DeleteCrosshairConfirmationWindow(string profileName)
    {
        InitializeComponent();
        ProfileNameText.Text = $"Deseja excluir a mira “{profileName}”?";
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void Delete_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
