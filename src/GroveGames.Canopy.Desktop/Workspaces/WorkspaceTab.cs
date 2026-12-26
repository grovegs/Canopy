using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using GroveGames.Canopy.Host.Engines;
using GroveGames.Canopy.Host.Projects;

namespace GroveGames.Canopy.Desktop.Workspaces;

// Shows which game a tab belongs to with an icon, and what it works on with the topic of its conversation.
internal sealed class WorkspaceTab : Border
{
    private const int IconSize = 18;
    private const int IconPixels = IconSize * 2;

    private readonly WorkspaceView _view;
    private readonly Ellipse _dot;
    private readonly Border _icon;
    private readonly TextBlock _title;
    private readonly TextBox _editor;

    public WorkspaceView View => _view;
    protected override Type StyleKeyOverride => typeof(Border);

    public event Action<WorkspaceTab>? Selected;
    public event Action<WorkspaceTab>? CloseRequested;

    public WorkspaceTab(WorkspaceView view)
    {
        ArgumentNullException.ThrowIfNull(view);

        _view = view;
        _dot = new Ellipse { Width = 7, Height = 7, VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
        _icon = new Border { Width = IconSize, Height = IconSize, CornerRadius = new CornerRadius(4), ClipToBounds = true, VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
        _title = new TextBlock { Background = Brushes.Transparent, MaxWidth = 200, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        _editor = new TextBox { Width = 200, MinHeight = 0, Padding = new Thickness(6, 2), IsVisible = false };
        var close = new Button { Content = "✕", FontSize = 10, Padding = new Thickness(6, 3) };
        close.Classes.Add("quiet");
        close.Click += (_, _) => CloseRequested?.Invoke(this);
        Classes.Add("tab");
        Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _icon, _title, _editor, _dot, close } };
        _title.DoubleTapped += (_, _) => StartRename();
        _editor.KeyDown += OnEditorKeyDown;
        _editor.LostFocus += (_, _) => EndRename(true);
        view.ActivityChanged += ShowActivity;
        ToolTip.SetTip(this, view.Project.Directory);
        ToolTip.AddToolTipOpeningHandler(this, (_, _) => ShowDetails());
        ShowActivity();

        if (view.Engine is { } engine)
        {
            _ = ShowIconAsync(engine);
        }
    }

    public void SetSelected(bool isSelected)
    {
        Classes.Set("selected", isSelected);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        if (e.GetCurrentPoint(this).Properties.IsMiddleButtonPressed)
        {
            CloseRequested?.Invoke(this);
            return;
        }

        Selected?.Invoke(this);
    }

    internal void StartRename()
    {
        _editor.Text = _view.Title;
        _title.IsVisible = false;
        _editor.IsVisible = true;
        _editor.Focus();
        _editor.SelectAll();
    }

    private void EndRename(bool isKept)
    {
        if (!_editor.IsVisible)
        {
            return;
        }

        _editor.IsVisible = false;
        _title.IsVisible = true;
        var name = _editor.Text?.Trim() ?? string.Empty;

        if (isKept && name != _view.Title)
        {
            _view.Chat.Rename(name);
        }
    }

    private async Task ShowIconAsync(IEngine engine)
    {
        _icon.IsVisible = true;
        var drawing = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(engine.Icon), StrokeThickness = 1.3, StrokeJoin = PenLineJoin.Round, Stretch = Stretch.Uniform, Margin = new Thickness(1) };
        _icon.Child = drawing;

        // A large project has many files to look through.
        var bitmap = await Task.Run(() => ReadIcon(engine));

        if (bitmap is not null)
        {
            _icon.Child = new Image { Source = bitmap, Stretch = Stretch.UniformToFill };
        }
    }

    private Bitmap? ReadIcon(IEngine engine)
    {
        try
        {
            if (engine.FindGameIcon(_view.Project.Directory) is not { } path)
            {
                return null;
            }

            using var stream = File.OpenRead(path);
            return Bitmap.DecodeToWidth(stream, IconPixels);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            // Not an image after all.
            return null;
        }
    }

    // Orange asks for an answer, gray only says that work goes on.
    private void ShowActivity()
    {
        _title.Text = _view.Title;
        _dot.IsVisible = _view.NeedsAnswer || _view.Chat.IsWorking;
        _dot.Classes.Set("attention", _view.NeedsAnswer);
    }

    private void ShowDetails()
    {
        var project = _view.Project;
        var branch = GitWorktrees.ReadBranch(project.Directory);
        ToolTip.SetTip(this, $"{_view.Title}\n\n{project.Name}{(_view.Engine is { } engine ? $"  ·  {engine.Name}" : string.Empty)}{(branch is null ? string.Empty : $"  ·  {branch}")}\n{project.Directory}\n\nDouble-click to rename");
    }

    private void OnEditorKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Escape)
        {
            e.Handled = true;
            EndRename(e.Key == Key.Enter);
        }
    }
}
