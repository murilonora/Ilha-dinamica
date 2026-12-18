using System.Windows;

namespace SpotIsland;

public partial class CityDialog : Window
{
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(System.IntPtr hwnd, int attr, ref int value, int size);

    public CityDialog(Window? owner = null)
    {
        InitializeComponent();
        if (owner != null) Owner = owner;
        CityBox.Text = Settings.WeatherCity ?? "";
        Loaded += (_, _) => { CityBox.Focus(); CityBox.SelectAll(); };
        if (owner == null) WindowStartupLocation = WindowStartupLocation.CenterScreen;
        SourceInitialized += (_, _) =>
        {
            int on = 1;
            DwmSetWindowAttribute(new System.Windows.Interop.WindowInteropHelper(this).Handle, 20, ref on, sizeof(int));
        };
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(CityBox.Text)) return;
        SaveButton.IsEnabled = false;
        var found = await WeatherService.FindCityAsync(CityBox.Text);
        SaveButton.IsEnabled = true;
        if (found == null)
        {
            StatusText.Text = "Não encontrei essa cidade. Confira o nome e a conexão com a internet.";
            StatusText.Visibility = Visibility.Visible;
            return;
        }
        Settings.SetWeatherCity(found.Value.name, found.Value.lat, found.Value.lon);
        WeatherService.Invalidate();
        Close();
    }

    private void UseLocation_Click(object sender, RoutedEventArgs e)
    {
        Settings.SetWeatherCity(null);
        WeatherService.Invalidate();
        Close();
    }
}
