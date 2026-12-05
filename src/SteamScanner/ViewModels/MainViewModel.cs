using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using SteamScanner.Models;
using SteamScanner.Services;
using SteamScanner.Vdf;
using SteamScanner.Views;

namespace SteamScanner.ViewModels;

/// <summary>Drives the main window: account/API key, the scanned game list, selection totals, and export.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    private readonly ScanOrchestrator _orchestrator = new();
    private readonly AppSettings _settings;
    private CancellationTokenSource? _scanCts;

    public ObservableCollection<SteamAccount> Accounts { get; } = new();
    public ObservableCollection<GameRowViewModel> Games { get; } = new();
    public ICollectionView GamesView { get; }

    [ObservableProperty]
    private SteamAccount? selectedAccount;

    [ObservableProperty]
    private string apiKey = string.Empty;

    [ObservableProperty]
    private string statusMessage = "Elige una cuenta y pulsa Escanear.";

    [ObservableProperty]
    private bool isScanning;

    [ObservableProperty]
    private string filterText = string.Empty;

    [ObservableProperty]
    private string targetPath = string.Empty;

    [ObservableProperty]
    private string selectionSummary = "Sin juegos cargados todavía.";

    [ObservableProperty]
    private string freeSpaceSummary = string.Empty;

    /// <summary>Null = no destination chosen or its free space couldn't be read; true/false = fits or not.</summary>
    [ObservableProperty]
    private bool? fitsTarget;

    [ObservableProperty]
    private AppTheme currentTheme;

    [ObservableProperty]
    private string themeToggleIcon = "Oscuro";

    [ObservableProperty]
    private string themeToggleTooltip = "Cambiar a tema oscuro";

    public MainViewModel()
    {
        GamesView = CollectionViewSource.GetDefaultView(Games);
        GamesView.Filter = FilterGame;

        _settings = SettingsStore.Load();
        // ApiKey is deliberately not restored here: it only ever lives in memory for this run.
        TargetPath = _settings.LastTargetPath ?? string.Empty;

        CurrentTheme = _settings.Theme;
        ApplyTheme(CurrentTheme);

        LoadAccounts();
    }

    [RelayCommand]
    private void ToggleTheme()
    {
        CurrentTheme = CurrentTheme == AppTheme.Light ? AppTheme.Dark : AppTheme.Light;
        ApplyTheme(CurrentTheme);

        _settings.Theme = CurrentTheme;
        SettingsStore.Save(_settings);
    }

    private void ApplyTheme(AppTheme theme)
    {
        ThemeManager.Apply(theme);
        // Label names the mode a click switches TO, since emoji glyphs don't render reliably in every
        // Windows font/locale configuration — plain text is guaranteed to show correctly everywhere.
        ThemeToggleIcon = theme == AppTheme.Dark ? "Claro" : "Oscuro";
        ThemeToggleTooltip = theme == AppTheme.Dark ? "Cambiar a tema claro" : "Cambiar a tema oscuro";
    }

    private void LoadAccounts()
    {
        try
        {
            var steamPath = SteamPaths.FindInstallPath();
            if (steamPath == null)
            {
                StatusMessage = "No se encontró una instalación de Steam en este equipo.";
                return;
            }

            foreach (var account in LoginUsersReader.GetAccounts(steamPath))
            {
                Accounts.Add(account);
            }

            SelectedAccount = Accounts.FirstOrDefault(a => a.SteamId64 == _settings.LastSteamId64) ?? Accounts.FirstOrDefault();

            if (Accounts.Count == 0)
            {
                StatusMessage = "No se encontraron cuentas en config\\loginusers.vdf. Inicia sesión en Steam al menos una vez.";
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusMessage = $"No se pudieron leer las cuentas de Steam: {ex.Message}";
        }
    }

    private bool FilterGame(object obj) =>
        obj is GameRowViewModel row &&
        (string.IsNullOrWhiteSpace(FilterText) || row.Name.Contains(FilterText, StringComparison.OrdinalIgnoreCase));

    partial void OnFilterTextChanged(string value) => GamesView.Refresh();

    partial void OnTargetPathChanged(string value) => RecomputeEstimate();

    partial void OnIsScanningChanged(bool value)
    {
        ScanCommand.NotifyCanExecuteChanged();
        CancelCommand.NotifyCanExecuteChanged();
    }

    partial void OnSelectedAccountChanged(SteamAccount? value) => ScanCommand.NotifyCanExecuteChanged();

    private bool CanScan() => !IsScanning && SelectedAccount != null;

    [RelayCommand(CanExecute = nameof(CanScan))]
    private async Task ScanAsync()
    {
        if (SelectedAccount == null)
        {
            return;
        }

        IsScanning = true;
        _scanCts = new CancellationTokenSource();
        var progress = new Progress<string>(msg => StatusMessage = msg);

        try
        {
            _settings.LastSteamId64 = SelectedAccount.SteamId64;
            _settings.LastTargetPath = TargetPath;
            SettingsStore.Save(_settings);

            var result = await _orchestrator.ScanAsync(SelectedAccount, ApiKey, progress, _scanCts.Token);

            foreach (var row in Games)
            {
                row.PropertyChanged -= OnRowPropertyChanged;
            }

            Games.Clear();
            foreach (var game in result.Games.OrderByDescending(g => g.InstallBytes))
            {
                var row = new GameRowViewModel(game, isSelected: game.IsInstalled);
                row.PropertyChanged += OnRowPropertyChanged;
                Games.Add(row);
            }

            StatusMessage = $"Listo: {Games.Count} juego(s) encontrados.";
            RecomputeEstimate();
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Escaneo cancelado.";
        }
        catch (Exception ex) when (ex is SteamApiException or InvalidOperationException)
        {
            StatusMessage = ex.Message;
        }
        finally
        {
            IsScanning = false;
            _scanCts?.Dispose();
            _scanCts = null;
        }
    }

    private bool CanCancel() => IsScanning;

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel() => _scanCts?.Cancel();

    [RelayCommand]
    private void SelectAll()
    {
        foreach (var row in Games)
        {
            row.IsSelected = true;
        }
    }

    [RelayCommand]
    private void SelectNone()
    {
        foreach (var row in Games)
        {
            row.IsSelected = false;
        }
    }

    [RelayCommand]
    private void SelectInstalledOnly()
    {
        foreach (var row in Games)
        {
            row.IsSelected = row.IsInstalled;
        }
    }

    [RelayCommand]
    private void BrowseTarget()
    {
        var dialog = new OpenFolderDialog { Title = "Elige la carpeta o unidad de respaldo" };
        if (!string.IsNullOrWhiteSpace(TargetPath) && Directory.Exists(TargetPath))
        {
            dialog.InitialDirectory = TargetPath;
        }

        if (dialog.ShowDialog() == true)
        {
            TargetPath = dialog.FolderName;
        }
    }

    [RelayCommand]
    private void ExportCsv() => Export(InventoryExporter.ExportCsv, "CSV (*.csv)|*.csv", "steam-backup-inventory.csv");

    [RelayCommand]
    private void ExportJson() => Export(InventoryExporter.ExportJson, "JSON (*.json)|*.json", "steam-backup-inventory.json");

    private void Export(Action<IEnumerable<GameEntry>, string> exporter, string filter, string defaultFileName)
    {
        var dialog = new SaveFileDialog { Filter = filter, FileName = defaultFileName };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            exporter(Games.Select(g => g.Game), dialog.FileName);
            StatusMessage = $"Exportado a {dialog.FileName}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusMessage = $"No se pudo exportar: {ex.Message}";
        }
    }

    private void OnRowPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(GameRowViewModel.IsSelected))
        {
            RecomputeEstimate();
        }
    }

    private void RecomputeEstimate()
    {
        var selected = Games.Where(g => g.IsSelected).Select(g => g.Game).ToList();
        var estimate = BackupEstimateCalculator.Calculate(selected, TargetPath);

        SelectionSummary = selected.Count == 0
            ? "Ningún juego seleccionado."
            : $"{selected.Count} juego(s) seleccionados · {ByteSizeFormatter.Format(estimate.RequiredBytes)} necesarios" +
              (estimate.UnknownCount > 0 ? $" · {estimate.UnknownCount} sin datos de tamaño" : string.Empty);

        if (estimate.TargetFreeBytes is { } free)
        {
            FitsTarget = estimate.Fits;
            FreeSpaceSummary = estimate.Fits == true
                ? $"Cabe en \"{TargetPath}\" (libres {ByteSizeFormatter.Format(free)})"
                : $"No cabe en \"{TargetPath}\": faltan {ByteSizeFormatter.Format(estimate.ShortfallBytes ?? 0)} (libres {ByteSizeFormatter.Format(free)})";
        }
        else
        {
            FitsTarget = null;
            FreeSpaceSummary = string.IsNullOrWhiteSpace(TargetPath)
                ? "Elige una carpeta o unidad destino para comparar el espacio libre."
                : "No se pudo leer el espacio libre de ese destino.";
        }
    }
}
