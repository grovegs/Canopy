using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace GroveGames.Canopy.App.Mobile;

public sealed partial class WelcomePage : UserControl
{
    private bool? _isWide;

    public event Action? ConnectChosen;
    public event Action? ExampleChosen;
    public event Action? SettingsChosen;

    public WelcomePage()
    {
        InitializeComponent();
        ConnectButton.Click += (_, _) => ConnectChosen?.Invoke();
        ExampleButton.Click += (_, _) => ExampleChosen?.Invoke();
        SettingsButton.Click += (_, _) => SettingsChosen?.Invoke();
        Arrange(false);
    }

    public void SetSafeArea(Thickness safe)
    {
        Body.Margin = new Thickness(20 + safe.Left, 20, 20 + safe.Right, 20 + safe.Bottom);
        SettingsButton.Margin = new Thickness(0, 8 + safe.Top, 12 + safe.Right, 0);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Arrange(e.NewSize.Width > e.NewSize.Height);
    }

    private void Arrange(bool isWide)
    {
        if (_isWide == isWide)
        {
            return;
        }

        _isWide = isWide;
        Root.ColumnDefinitions = new ColumnDefinitions(isWide ? "*,*" : "*");
        Root.RowDefinitions = new RowDefinitions(isWide ? "*" : "*,Auto");
        Grid.SetColumn(Body, isWide ? 1 : 0);
        Grid.SetRow(Body, isWide ? 0 : 1);
        Grid.SetColumn(SettingsButton, isWide ? 1 : 0);
        Body.VerticalAlignment = isWide ? VerticalAlignment.Center : VerticalAlignment.Bottom;
    }
}
