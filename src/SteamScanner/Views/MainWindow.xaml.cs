using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using SteamScanner.Models;
using SteamScanner.ViewModels;

namespace SteamScanner.Views;

/// <summary>Interaction logic for MainWindow.xaml</summary>
public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _viewModel;
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;

        SourceInitialized += (_, _) => ApplyTitleBarTheme(_viewModel.CurrentTheme);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.CurrentTheme))
        {
            ApplyTitleBarTheme(_viewModel.CurrentTheme);
        }
    }

    /// <summary>
    /// Best-effort: makes the native title bar follow the theme too (Windows 10 1809+ / Windows 11).
    /// Silently does nothing on older Windows — the content area is themed regardless.
    /// </summary>
    private void ApplyTitleBarTheme(AppTheme theme)
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero)
            {
                return;
            }

            var useDark = theme == AppTheme.Dark ? 1 : 0;
            // 20 = DWMWA_USE_IMMERSIVE_DARK_MODE (post-20H1); 19 is the same attribute on earlier 1809/1903 builds.
            if (DwmSetWindowAttribute(hwnd, 20, ref useDark, sizeof(int)) != 0)
            {
                DwmSetWindowAttribute(hwnd, 19, ref useDark, sizeof(int));
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            // Not available on this Windows version; the window still works, just without a themed chrome.
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int valueSize);
}
