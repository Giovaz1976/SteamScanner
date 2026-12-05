using CommunityToolkit.Mvvm.ComponentModel;
using SteamScanner.Models;
using SteamScanner.Services;

namespace SteamScanner.ViewModels;

/// <summary>One row of the games <c>DataGrid</c>: a <see cref="GameEntry"/> plus whether it's checked for backup.</summary>
public sealed partial class GameRowViewModel : ObservableObject
{
    public GameEntry Game { get; }

    [ObservableProperty]
    private bool isSelected;

    public GameRowViewModel(GameEntry game, bool isSelected)
    {
        Game = game;
        this.isSelected = isSelected;
    }

    public uint AppId => Game.AppId;
    public string Name => Game.Name;
    public bool IsInstalled => Game.IsInstalled;
    public bool? IsOwned => Game.IsOwned;

    public string SizeDisplay => Game.SizeSource is SizeSource.Unknown or SizeSource.Unavailable
        ? "—"
        : ByteSizeFormatter.Format(Game.InstallBytes);

    public string SavesDisplay => Game.SavesBytes > 0 ? ByteSizeFormatter.Format(Game.SavesBytes) : "—";

    public string LibraryDisplay => string.IsNullOrEmpty(Game.LibraryPath) ? "—" : Game.LibraryPath;

    public string SourceDisplay => Game.SizeSource switch
    {
        SizeSource.Manifest => "Exacto (instalado)",
        SizeSource.Pics => "Estimado (Steam)",
        SizeSource.Unavailable => "No disponible en Windows",
        _ => "Sin datos",
    };

    public string StatusDisplay => Game switch
    {
        { IsInstalledButNotOwned: true } => "Instalado (fuera de tu biblioteca)",
        { IsInstalled: true } => "Instalado",
        { IsOwned: true } => "No instalado",
        _ => "—",
    };
}
