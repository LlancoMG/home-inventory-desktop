using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using HomeInventory.Desktop.Data;
using HomeInventory.Desktop.Services;
using Xunit;

namespace HomeInventory.Desktop.Tests;

/// <summary>
/// T-12.04: instalador con Velopack sin búsqueda de actualizaciones. Se prueba
/// la versión que ve el usuario y que la instalación no pise la carpeta de datos.
/// </summary>
public sealed class InstallerTests
{
    private const string pack_id = "HomeInventory";

    [Fact]
    public void Describe_DropsTheSourceRevisionSuffix()
    {
        var assembly = BuildAssembly(new AssemblyInformationalVersionAttribute("1.2.3+abc123"), version: null);

        Assert.Equal("1.2.3", AppVersionInfo.Describe(assembly));
    }

    [Fact]
    public void Describe_KeepsAPreReleaseLabel()
    {
        var assembly = BuildAssembly(new AssemblyInformationalVersionAttribute("1.0.0-beta.2"), version: null);

        Assert.Equal("1.0.0-beta.2", AppVersionInfo.Describe(assembly));
    }

    [Fact]
    public void Describe_WithoutInformationalVersion_UsesTheAssemblyVersion()
    {
        var assembly = BuildAssembly(informational: null, version: new Version(2, 5, 1, 0));

        Assert.Equal("2.5.1", AppVersionInfo.Describe(assembly));
    }

    [Fact]
    public void Label_ShowsTheCurrentVersion()
    {
        Assert.False(string.IsNullOrWhiteSpace(AppVersionInfo.Current));
        Assert.DoesNotContain("+", AppVersionInfo.Current, StringComparison.Ordinal);
        Assert.Equal($"Inventario del Hogar, versión {AppVersionInfo.Current}", AppVersionInfo.Label);
    }

    /// <summary>
    /// Velopack instala en %LOCALAPPDATA%\&lt;packId&gt; y al desinstalar borra esa
    /// carpeta completa: nunca debe coincidir con la carpeta de datos.
    /// </summary>
    [Fact]
    public void InstallFolder_IsNotTheDataFolder()
    {
        var previous = Environment.GetEnvironmentVariable("HOMEINVENTORY_DATA_DIR");
        try
        {
            Environment.SetEnvironmentVariable("HOMEINVENTORY_DATA_DIR", null);
            var data_folder = Path.GetFullPath(DesktopPaths.ResolveDataDirectory()).TrimEnd(Path.DirectorySeparatorChar);
            var install_folder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                pack_id);

            Assert.NotEqual(install_folder, data_folder, StringComparer.OrdinalIgnoreCase);
            Assert.False(data_folder.StartsWith(install_folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Environment.SetEnvironmentVariable("HOMEINVENTORY_DATA_DIR", previous);
        }
    }

    [Fact]
    public void PublishScript_PacksWithTheExpectedIdAndExecutable()
    {
        var root = FindRepositoryRoot();
        var script = File.ReadAllText(Path.Combine(root, "tools", "publish-release.ps1"));
        var tools = File.ReadAllText(Path.Combine(root, ".config", "dotnet-tools.json"));

        Assert.Contains($"--packId {pack_id}", script, StringComparison.Ordinal);
        Assert.Contains("--mainExe HomeInventory.Desktop.exe", script, StringComparison.Ordinal);
        Assert.Contains("--self-contained true", script, StringComparison.Ordinal);
        Assert.Contains("\"vpk\"", tools, StringComparison.Ordinal);
        Assert.Equal("HomeInventory.Desktop.exe", Path.GetFileName(typeof(App).Assembly.Location).Replace(".dll", ".exe", StringComparison.Ordinal));
    }

    [Fact]
    public void Program_IsTheStartupObject()
    {
        var entry_point = typeof(App).Assembly.EntryPoint;

        Assert.NotNull(entry_point);
        Assert.Equal(typeof(Program), entry_point!.DeclaringType);
    }

    private static Assembly BuildAssembly(AssemblyInformationalVersionAttribute? informational, Version? version)
    {
        var name = new AssemblyName($"VersionProbe{Guid.NewGuid():N}") { Version = version };
        var builder = AssemblyBuilder.DefineDynamicAssembly(name, AssemblyBuilderAccess.Run);
        if (informational is not null)
        {
            builder.SetCustomAttribute(new CustomAttributeBuilder(
                typeof(AssemblyInformationalVersionAttribute).GetConstructor([typeof(string)])!,
                [informational.InformationalVersion]));
        }

        return builder;
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "HomeInventory.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("No se encontró HomeInventory.sln.");
    }
}
