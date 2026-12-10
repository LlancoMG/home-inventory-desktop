using System.IO;

namespace HomeInventory.Desktop.Data;

public static class DesktopPaths
{
    private const string data_directory_variable = "HOMEINVENTORY_DATA_DIR";

    public static string ResolveDataDirectory()
    {
        var override_directory = Environment.GetEnvironmentVariable(data_directory_variable);
        if (!string.IsNullOrWhiteSpace(override_directory))
        {
            return Path.GetFullPath(override_directory);
        }

        var local_application_data = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(local_application_data, "InventarioDelHogar");
    }
}
