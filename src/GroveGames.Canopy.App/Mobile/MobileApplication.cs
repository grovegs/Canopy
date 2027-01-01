using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform;
using Avalonia.Styling;
using GroveGames.Canopy.App.Motions;
using GroveGames.Canopy.Host.Remote;

namespace GroveGames.Canopy.App.Mobile;

public abstract class MobileApplication : Application
{
    private readonly string _deviceName;
    private readonly string _dataDirectory;
    private MobileView? _view;

    public event Action? Drawn;

    protected MobileApplication(string deviceName)
    {
        ArgumentException.ThrowIfNullOrEmpty(deviceName);

        _deviceName = deviceName;
        _dataDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create), "canopy");
    }

    protected virtual bool AllowsMotion()
    {
        return true;
    }

    public override void Initialize()
    {
        Name = "Canopy";
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new Theme());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        Directory.CreateDirectory(_dataDirectory);
        var computers = new RemoteComputers(_dataDirectory, _deviceName, null, TimeProvider.System);
        computers.Start();
        var view = new MobileView(computers, _dataDirectory, TimeProvider.System);
        Motion.SetCurrent(view, new Motion(TimeProvider.System, AllowsMotion));
        view.Drawn += () => Drawn?.Invoke();
        _view = view;

        if (ApplicationLifetime is IActivityApplicationLifetime activity)
        {
            activity.MainViewFactory = TakeView;
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime single)
        {
            single.MainView = view;
        }

        if (this.TryGetFeature<IActivatableLifetime>() is { } lifetime)
        {
            lifetime.Activated += OnActivated;
            lifetime.Deactivated += OnDeactivated;
        }

        base.OnFrameworkInitializationCompleted();
    }

    private Control TakeView()
    {
        if (_view!.Parent is ContentControl old)
        {
            old.Content = null;
        }

        return _view;
    }

    private void OnActivated(object? sender, ActivatedEventArgs e)
    {
        if (e is ProtocolActivatedEventArgs link)
        {
            _view!.OpenLink(link.Uri.OriginalString);
        }
        else if (e.Kind == ActivationKind.Background)
        {
            _view!.Return();
        }
    }

    private void OnDeactivated(object? sender, ActivatedEventArgs e)
    {
        if (e.Kind == ActivationKind.Background)
        {
            _view!.Leave();
        }
    }
}
