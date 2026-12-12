using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using UpsTools.Services;
using UpsTools.ViewModels;

namespace UpsTools.Views;

public partial class ConfigurationView : UserControl
{
    private const string ProjectUrl = "https://github.com/dkozlov-ua/ups-tools";
    private const string RowName = "UpsRow";
    private const string GripName = "UpsGrip";

    private Point _pressedAt;
    private UpsUnit? _pressed;
    private InsertionAdorner? _insertion;

    public ConfigurationView() => InitializeComponent();

    private AppController Controller => (AppController)DataContext;

    private async void AddUps_Click(object sender, RoutedEventArgs e)
    {
        var controller = Controller;
        var owner = Window.GetWindow(this)!;

        // The dialog needs the Bluetooth links to itself: a UPS accepts one connection at a time.
        await controller.StopMonitoringAsync();

        var dialog = new PairWindow(controller.Drivers, controller.Log, controller.KnownUserId, () => controller.NetworkUpses) { Owner = owner };
        if (dialog.ShowDialog() == true && dialog.Result is { } paired)
            await controller.PairAsync(paired, dialog.ResultLabel);
        else
            controller.StartMonitoring();
    }

    private void NewCode_Click(object sender, RoutedEventArgs e)
    {
        var question = "Make a new sharing code? The other PCs stop sharing with this one until they are given the new code.";
        if (MessageBox.Show(Window.GetWindow(this)!, question, "UPS Tools", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            Controller.Sharing.NewCode();
    }

    private void CopyCode_Click(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(Controller.Sharing.Code); } catch { /* the clipboard is busy */ }
    }

    private async void Forget_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not UpsUnit unit) return;
        var scripts = unit.Settings.Scripts.Values.Sum(list => list.Count);
        var question = scripts == 0
            ? $"Stop monitoring {unit.Title} and forget it?"
            : $"Stop monitoring {unit.Title} and forget it, with its {(scripts == 1 ? "script" : $"{scripts} scripts")}?";
        var result = MessageBox.Show(Window.GetWindow(this)!, question, "UPS Tools", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result == MessageBoxResult.Yes) await Controller.ForgetAsync(unit);
    }

    // ---- Reordering the UPSes: drag the handle, Alt+Up / Alt+Down, or the row's context menu ----

    private void MoveUpsUp_Click(object sender, RoutedEventArgs e) => MoveBy((sender as FrameworkElement)?.DataContext, -1);
    private void MoveUpsDown_Click(object sender, RoutedEventArgs e) => MoveBy((sender as FrameworkElement)?.DataContext, +1);

    private void UpsRow_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.System || Keyboard.Modifiers != ModifierKeys.Alt) return;
        var by = e.SystemKey switch { Key.Up => -1, Key.Down => +1, _ => 0 };
        if (by == 0) return;
        e.Handled = true;
        MoveBy((sender as FrameworkElement)?.DataContext, by);
    }

    private void MoveBy(object? dataContext, int by)
    {
        if (dataContext is not UpsUnit unit) return;
        Controller.Move(unit, Controller.Upses.IndexOf(unit) + by);
        FocusGrip(unit);
    }

    private void UpsGrip_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _pressed = (sender as FrameworkElement)?.DataContext as UpsUnit;
        _pressedAt = e.GetPosition(this);
        if (sender is UIElement grip)
        {
            grip.Focus();
            // The handle is narrow: without the capture, a quick drag leaves it before it counts as one.
            grip.CaptureMouse();
        }
    }

    private void UpsGrip_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e) => EndPress(sender);

    private void EndPress(object sender)
    {
        _pressed = null;
        if (sender is UIElement { IsMouseCaptured: true } grip) grip.ReleaseMouseCapture();
    }

    private void UpsGrip_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_pressed is not { } unit) return;
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            EndPress(sender);
            return;
        }

        var moved = e.GetPosition(this) - _pressedAt;
        if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        EndPress(sender);
        var row = RowOf(sender as DependencyObject);
        if (row is not null) row.Opacity = 0.5;
        try
        {
            DragDrop.DoDragDrop((DependencyObject)sender, new DataObject(typeof(UpsUnit), unit), DragDropEffects.Move);
        }
        finally
        {
            if (row is not null) row.Opacity = 1;
            ShowInsertion(null, false);
        }
    }

    private void Upses_PreviewDragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(typeof(UpsUnit))) return;
        e.Handled = true;
        if (DropTarget(e) is { } target)
        {
            e.Effects = DragDropEffects.Move;
            ShowInsertion(target.Index == target.From ? null : target.Row, target.After);
        }
        else
        {
            e.Effects = DragDropEffects.None;
            ShowInsertion(null, false);
        }
    }

    private void Upses_DragLeave(object sender, DragEventArgs e) => ShowInsertion(null, false);

    private void Upses_PreviewDrop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(typeof(UpsUnit))) return;
        e.Handled = true;
        ShowInsertion(null, false);
        if (DropTarget(e) is not { } target) return;
        Controller.Move(target.Unit, target.Index);
        FocusGrip(target.Unit);
    }

    private sealed record Target(UpsUnit Unit, FrameworkElement Row, bool After, int From, int Index);

    /// <summary>Where the dragged UPS would go: before or after the row under the mouse.</summary>
    private Target? DropTarget(DragEventArgs e)
    {
        if (e.Data.GetData(typeof(UpsUnit)) is not UpsUnit unit) return null;
        if (RowOf(e.OriginalSource as DependencyObject) is not { DataContext: UpsUnit over } row) return null;

        var after = e.GetPosition(row).Y > row.ActualHeight / 2;
        var from = Controller.Upses.IndexOf(unit);
        var index = Controller.Upses.IndexOf(over) + (after ? 1 : 0);
        if (index > from) index--;
        return new Target(unit, row, after, from, index);
    }

    private void ShowInsertion(FrameworkElement? row, bool after)
    {
        if (_insertion is not null && (_insertion.AdornedElement != row || _insertion.After != after))
        {
            AdornerLayer.GetAdornerLayer(_insertion.AdornedElement)?.Remove(_insertion);
            _insertion = null;
        }
        if (row is null || _insertion is not null || AdornerLayer.GetAdornerLayer(row) is not { } layer) return;

        _insertion = new InsertionAdorner(row, after, (Brush)FindResource("AccentFillColorDefaultBrush"));
        layer.Add(_insertion);
    }

    private void FocusGrip(UpsUnit unit) =>
        Dispatcher.InvokeAsync(() =>
        {
            var row = Descendants(this).OfType<FrameworkElement>().FirstOrDefault(fe => fe.Name == RowName && fe.DataContext == unit);
            if (row is not null && Descendants(row).OfType<FrameworkElement>().FirstOrDefault(fe => fe.Name == GripName) is { } grip)
                grip.Focus();
        }, System.Windows.Threading.DispatcherPriority.Loaded);

    private static FrameworkElement? RowOf(DependencyObject? element)
    {
        for (var d = element; d is not null;
             d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
            if (d is FrameworkElement { Name: RowName } row) return row;
        return null;
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var d in Descendants(child)) yield return d;
        }
    }

    /// <summary>Enter applies the name typed so far.</summary>
    private void Name_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && sender is TextBox box) box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
    }

    /// <summary>A number box shows the value in effect once it loses focus (its Tag is its <see cref="NumberSetting"/>).</summary>
    private void Number_LostFocus(object sender, RoutedEventArgs e) => ((NumberSetting)((FrameworkElement)sender).Tag).Normalize();

    private void OpenSettingsFolder_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(Controller.SettingsFolder);
        Open(Controller.SettingsFolder);
    }

    private void OpenLog_Click(object sender, RoutedEventArgs e)
    {
        if (File.Exists(Controller.Log.FilePath)) Open(Controller.Log.FilePath);
    }

    private void TestNotification_Click(object sender, RoutedEventArgs e) => Controller.SendTestNotification();

    private void WindowsNotificationSettings_Click(object sender, RoutedEventArgs e) => Open("ms-settings:notifications");

    private void OpenGitHub_Click(object sender, RoutedEventArgs e) => Open(ProjectUrl);

    private async void Update_Click(object sender, RoutedEventArgs e) => await Controller.Configuration.Update.ActAsync();

    private void WhatsNew_Click(object sender, RoutedEventArgs e)
    {
        if (Controller.Configuration.Update.ReleasePage is { Length: > 0 } page) Open(page);
    }

    private static void Open(string target) => Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();
}
