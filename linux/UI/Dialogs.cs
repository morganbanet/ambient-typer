using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace AmbientTyper;

/// <summary>A small themed message box.</summary>
static class Dialogs
{
    public static Task ShowMessageAsync(Window owner, string title, string message)
    {
        var dialog = new Window
        {
            Title = title,
            Width = 440,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Palette.B(Palette.Bg),
            Icon = owner.Icon,
            ShowInTaskbar = false,
        };
        var ok = new PillButton("OK", primary: true) { HorizontalAlignment = HorizontalAlignment.Right };
        ok.Click += dialog.Close;
        var panel = new StackPanel { Margin = new Thickness(24, 20), Spacing = 18 };
        panel.Children.Add(Ui.Bold(title, Palette.CardTitleSize));
        panel.Children.Add(Ui.Text(message, Palette.BodySize, Palette.Muted, wrap: true));
        panel.Children.Add(ok);
        dialog.Content = panel;
        return owner.IsVisible ? dialog.ShowDialog(owner) : Task.CompletedTask;
    }
}
