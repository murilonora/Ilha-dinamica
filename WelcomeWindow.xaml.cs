using System.Windows;
using System.Windows.Input;

namespace SpotIsland;

/// Boas-vindas curta, só na primeira vez que o app abre.
public partial class WelcomeWindow : Window
{
    public WelcomeWindow()
    {
        InitializeComponent();
        ClockHint.Text = $"Depois de {Settings.StandByMinutes} minutos sem mexer no PC, a tela vira um relógio grande com o clima. Mexer o mouse fecha.";
        MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        Closed += (_, _) => Settings.WelcomeShown = true;
    }

    private void Ok_Click(object sender, RoutedEventArgs e) => Close();

    private void Options_Click(object sender, RoutedEventArgs e)
    {
        Close();
        App.Instance?.OpenSettings();
    }
}
