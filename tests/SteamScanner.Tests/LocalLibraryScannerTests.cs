using SteamScanner.Models;
using SteamScanner.Vdf;

namespace SteamScanner.Tests;

public class LocalLibraryScannerTests
{
    private static string FixturesDir => Path.Combine(AppContext.BaseDirectory, "Fixtures");

    /// <summary>Copies the fixture files under a throwaway "steamapps" folder, mimicking a real Steam install dir.</summary>
    private static string CreateFakeSteamInstall()
    {
        var root = Path.Combine(Path.GetTempPath(), "SteamScannerTests_" + Guid.NewGuid());
        var steamapps = Path.Combine(root, "steamapps");
        Directory.CreateDirectory(steamapps);

        File.Copy(Path.Combine(FixturesDir, "libraryfolders.vdf"), Path.Combine(steamapps, "libraryfolders.vdf"));
        File.Copy(Path.Combine(FixturesDir, "appmanifest_223850.acf"), Path.Combine(steamapps, "appmanifest_223850.acf"));

        return root;
    }

    [Fact]
    public void GetLibraries_ParsesBothDeclaredFolders_PlusTheInstallPathItself()
    {
        var install = CreateFakeSteamInstall();
        try
        {
            var libraries = LocalLibraryScanner.GetLibraries(install);

            Assert.Equal(3, libraries.Count);
            Assert.Contains(libraries, l => l.Path.Equals(install, StringComparison.OrdinalIgnoreCase));
            Assert.Contains(libraries, l => l.Path.Equals(@"C:\Program Files (x86)\Steam", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(libraries, l => l.Path.Equals(@"F:\Steam_Games", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(install, recursive: true);
        }
    }

    [Fact]
    public void GetInstalledGames_ReadsExactSizeOnDiskFromManifest()
    {
        var install = CreateFakeSteamInstall();
        try
        {
            var libraries = new List<SteamLibrary> { new() { Path = install, IsAvailable = true } };
            var installed = LocalLibraryScanner.GetInstalledGames(libraries);

            Assert.True(installed.ContainsKey(223850));
            var game = installed[223850];
            Assert.Equal("3DMark", game.Name);
            Assert.Equal("3DMark", game.InstallDir);
            Assert.Equal(7772794846L, game.SizeOnDisk);
        }
        finally
        {
            Directory.Delete(install, recursive: true);
        }
    }

    [Fact]
    public void GetInstalledGames_SkipsLibrariesThatArentMounted()
    {
        var libraries = new List<SteamLibrary>
        {
            new() { Path = @"Z:\ThisDriveDoesNotExist\Steam", IsAvailable = false },
        };

        var installed = LocalLibraryScanner.GetInstalledGames(libraries);

        Assert.Empty(installed);
    }
}
