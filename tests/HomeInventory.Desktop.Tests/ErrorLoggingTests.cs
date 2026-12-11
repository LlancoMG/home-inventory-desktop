using System.IO;
using HomeInventory.Desktop.Services;
using HomeInventory.Desktop.ViewModels;
using HomeInventory.Desktop.Views;
using Xunit;

namespace HomeInventory.Desktop.Tests;

/// <summary>
/// Registro con Serilog, ocultación de secretos, lectura del registro, visor
/// «Registro de errores» y aviso ante errores no controlados (T-12.02).
/// </summary>
public sealed class ErrorLoggingTests : IDisposable
{
    private const string telegram_token = "123456789:AAH4kTq9Zx_secretTokenValue-1234567";
    private const string gemini_key = "AIzaSyDUMMYKEY1234567890abcdefghijk";

    private readonly string _logs_directory = Path.Combine(
        Path.GetTempPath(),
        "home-inventory-logs-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        AppLog.Close();
        if (Directory.Exists(_logs_directory))
        {
            Directory.Delete(_logs_directory, recursive: true);
        }
    }

    [Fact]
    public void Redact_RemovesTokensKeysAndSecretParameters()
    {
        var text =
            $"POST https://api.telegram.org/bot{telegram_token}/getUpdates falló; " +
            $"clave {gemini_key}; https://x.test/v1?key=abc123&model=flash; " +
            "x-goog-api-key: zzz999 Authorization=Bearer";

        var redacted_text = LogRedactor.Redact(text);

        Assert.DoesNotContain(telegram_token, redacted_text);
        Assert.DoesNotContain("secretTokenValue", redacted_text);
        Assert.DoesNotContain(gemini_key, redacted_text);
        Assert.DoesNotContain("abc123", redacted_text);
        Assert.DoesNotContain("zzz999", redacted_text);
        Assert.Contains("bot***/getUpdates", redacted_text);
        Assert.Contains("?key=***&model=flash", redacted_text);
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("Sin secretos: Alacena › Estante", "Sin secretos: Alacena › Estante")]
    public void Redact_LeavesOrdinaryTextUntouched(string? text, string expected)
    {
        Assert.Equal(expected, LogRedactor.Redact(text));
    }

    [Fact]
    public void AppLog_WithoutConfiguration_WritesNothingAndDoesNotFail()
    {
        AppLog.Close();

        AppLog.Information("Prueba", "nada");
        AppLog.Error("Prueba", new InvalidOperationException("nada"));

        Assert.Null(AppLog.LogsDirectory);
        Assert.False(Directory.Exists(_logs_directory));
    }

    [Fact]
    public void AppLog_WritesEntriesThatTheReaderParsesWithoutSecrets()
    {
        AppLog.Configure(_logs_directory);

        AppLog.Information("App", "Inicio");
        AppLog.Warning("Respaldo", "Carpeta lenta");
        AppLog.Error("Asistente", CreateThrownException($"Falló bot{telegram_token}/getMe"));
        AppLog.Fatal(" ", new InvalidOperationException("Sin origen"));
        AppLog.Close();

        var entries = ErrorLogReader.ReadRecent(_logs_directory);

        Assert.Equal(4, entries.Count);
        Assert.Equal(["FTL", "ERR", "WRN", "INF"], entries.Select(entry => entry.Level));
        Assert.Equal("App", entries[0].Source);
        var error = entries[1];
        Assert.Equal("Asistente", error.Source);
        Assert.True(error.IsError);
        Assert.Contains("InvalidOperationException", error.Message);
        Assert.Contains(nameof(CreateThrownException), error.Details);
        Assert.DoesNotContain("secretTokenValue", error.FullText);
        Assert.DoesNotContain(
            "secretTokenValue",
            File.ReadAllText(Directory.GetFiles(_logs_directory).Single()));
        Assert.StartsWith(AppLog.file_prefix, Path.GetFileName(Directory.GetFiles(_logs_directory).Single()));
    }

    [Fact]
    public void AppLog_ResolveLogsDirectory_UsesTheLogsFolderOfTheData()
    {
        Assert.Equal(Path.Combine("C:\\datos", "logs"), AppLog.ResolveLogsDirectory("C:\\datos"));
    }

    [Fact]
    public void Parse_GroupsDetailLinesAndIgnoresLinesWithoutHeader()
    {
        string[] lines =
        [
            "línea suelta antes de la primera cabecera",
            "2026-12-10T10:00:00.0000000-03:00 [ERR] [Inicio] System.Exception: Falló",
            "   at Algo.Metodo()",
            "",
            "   at Otro.Metodo()",
            "2026-12-10T10:01:00.0000000-03:00 [INF] [App] Inicio",
            "9999-99-99T99:99:99 [ERR] [Mal] fecha inválida",
        ];

        var entries = ErrorLogReader.Parse(lines);

        Assert.Equal(2, entries.Count);
        Assert.Equal("System.Exception: Falló", entries[0].Message);
        Assert.Equal($"   at Algo.Metodo(){Environment.NewLine}   at Otro.Metodo()", entries[0].Details);
        Assert.Equal("Inicio", entries[1].Message);
        Assert.Equal("9999-99-99T99:99:99 [ERR] [Mal] fecha inválida", entries[1].Details);
    }

    [Fact]
    public void ReadRecent_ReadsEveryFileNewestFirstAndRespectsTheLimit()
    {
        Directory.CreateDirectory(_logs_directory);
        var older = Path.Combine(_logs_directory, $"{AppLog.file_prefix}20261209.log");
        var newer = Path.Combine(_logs_directory, $"{AppLog.file_prefix}20261210.log");
        File.WriteAllLines(older, ["2026-12-09T10:00:00.0000000+00:00 [ERR] [A] viejo"]);
        File.WriteAllLines(newer,
        [
            "2026-12-10T10:00:00.0000000+00:00 [ERR] [B] nuevo 1",
            "2026-12-10T11:00:00.0000000+00:00 [WRN] [C] nuevo 2",
        ]);
        File.SetLastWriteTimeUtc(older, new DateTime(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc));
        File.SetLastWriteTimeUtc(newer, new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc));
        File.WriteAllText(Path.Combine(_logs_directory, "otro.txt"), "no es un registro");

        Assert.Equal(["nuevo 2", "nuevo 1", "viejo"], ErrorLogReader.ReadRecent(_logs_directory).Select(entry => entry.Message));
        Assert.Equal(["nuevo 2", "nuevo 1"], ErrorLogReader.ReadRecent(_logs_directory, 2).Select(entry => entry.Message));
        Assert.Empty(ErrorLogReader.ReadRecent(_logs_directory, 0));
        Assert.Empty(ErrorLogReader.ReadRecent(Path.Combine(_logs_directory, "no-existe")));
        Assert.Empty(ErrorLogReader.ReadRecent(" "));
    }

    [Theory]
    [InlineData("FTL", "Grave", true)]
    [InlineData("ERR", "Error", true)]
    [InlineData("WRN", "Aviso", false)]
    [InlineData("INF", "Información", false)]
    [InlineData("DBG", "DBG", false)]
    public void ErrorLogEntry_DescribesItsLevel(string level, string label, bool is_error)
    {
        var entry = new ErrorLogEntry(DateTimeOffset.UnixEpoch, level, "App", "Mensaje", string.Empty);

        Assert.Equal(label, entry.LevelLabel);
        Assert.Equal(is_error, entry.IsError);
        Assert.EndsWith($"[{level}] [App] Mensaje", entry.FullText);
        Assert.EndsWith("detalle", (entry with { Details = "detalle" }).FullText);
    }

    [Fact]
    public void ErrorLogViewModel_FiltersCopiesAndOpensTheFolder()
    {
        var copied = new List<string>();
        var opened = new List<string>();
        var error = new ErrorLogEntry(DateTimeOffset.UnixEpoch.AddHours(2), "ERR", "A", "Falló", "pila");
        var info = new ErrorLogEntry(DateTimeOffset.UnixEpoch.AddHours(1), "INF", "B", "Inicio", string.Empty);
        var view_model = new ErrorLogViewModel(_logs_directory, _ => [error, info], copied.Add, opened.Add);

        view_model.Refresh();

        Assert.Equal([error], view_model.Entries);
        Assert.Same(error, view_model.SelectedEntry);
        Assert.Equal("1 entrada", view_model.CountLabel);
        Assert.Contains(_logs_directory, view_model.LogsDirectoryLabel);

        view_model.ShowOnlyErrors = false;
        Assert.Equal([error, info], view_model.Entries);
        Assert.Same(error, view_model.SelectedEntry);
        Assert.Equal("2 entradas", view_model.CountLabel);

        view_model.CopyCommand.Execute(null);
        view_model.OpenFolderCommand.Execute(null);

        Assert.Equal(error.FullText, Assert.Single(copied));
        Assert.Equal(_logs_directory, Assert.Single(opened));
        Assert.Contains("copiado", view_model.StatusMessage);
    }

    [Fact]
    public void ErrorLogViewModel_WithoutLogsOrEntries_ExplainsItAndDisablesActions()
    {
        var copied = new List<string>();
        var view_model = new ErrorLogViewModel(null, _ => throw new InvalidOperationException(), copied.Add, _ => { });

        view_model.Refresh();
        view_model.CopyCommand.Execute(null);

        Assert.True(view_model.IsEmpty);
        Assert.False(view_model.HasSelection);
        Assert.False(view_model.CopyCommand.CanExecute(null));
        Assert.False(view_model.OpenFolderCommand.CanExecute(null));
        Assert.Contains("no está activo", view_model.LogsDirectoryLabel);
        Assert.Contains("No hay errores", view_model.EmptyText);
        Assert.Empty(copied);
        view_model.ShowOnlyErrors = false;
        Assert.Equal("El registro está vacío.", view_model.EmptyText);
        Assert.Throws<ArgumentNullException>(() => new ErrorLogViewModel(null, null!, _ => { }, _ => { }));
    }

    [Fact]
    public void UnhandledErrorPolicy_LogsAndShowsOneNoticeAtATime()
    {
        AppLog.Configure(_logs_directory);
        var policy = new UnhandledErrorPolicy();
        var notices = new List<string>();
        var nested_shown = true;

        var shown = policy.Report("Interfaz", new InvalidOperationException("primero"), message =>
        {
            notices.Add(message);
            nested_shown = policy.Report("Interfaz", new InvalidOperationException("segundo"), notices.Add);
        });
        AppLog.Close();

        Assert.True(shown);
        Assert.False(nested_shown);
        Assert.Equal(UnhandledErrorPolicy.user_message, Assert.Single(notices));
        Assert.Equal(2, ErrorLogReader.ReadRecent(_logs_directory).Count(entry => entry.Source == "Interfaz"));
        Assert.True(policy.Report("Interfaz", new InvalidOperationException("tercero"), notices.Add));
    }

    [Fact]
    public void BuildStartupMessage_HidesSecretsAndSaysWhereTheDetailIs()
    {
        var exception = new InvalidOperationException($"No responde bot{telegram_token}/getMe");

        var message = UnhandledErrorPolicy.BuildStartupMessage(exception, _logs_directory);

        Assert.DoesNotContain("secretTokenValue", message);
        Assert.Contains(_logs_directory, message);
        Assert.Contains("el registro de errores.", UnhandledErrorPolicy.BuildStartupMessage(exception, null));
    }

    [Fact]
    public void ErrorLogWindow_ShowsTheEntriesOfTheConfiguredLog()
    {
        AppLog.Configure(_logs_directory);
        AppLog.Error("Interfaz", new InvalidOperationException("Falló el plano"));

        BackupTests.RunOnStaWithDispatcher(() =>
        {
            var window = ErrorLogWindow.Create();
            window.ViewModel.Refresh();
            var content = (System.Windows.FrameworkElement)window.Content;
            content.Measure(new System.Windows.Size(980, 640));
            content.Arrange(new System.Windows.Rect(0, 0, 980, 640));
            content.UpdateLayout();

            Assert.True(content.ActualHeight > 0);
            Assert.Same(window.ViewModel, window.DataContext);
            Assert.Contains(_logs_directory, window.ViewModel.LogsDirectoryLabel);
            Assert.False(((System.Windows.Controls.ListView)window.FindName("EntriesList")).Items.IsEmpty);
            Assert.Contains("Falló el plano", ((System.Windows.Controls.TextBox)window.FindName("DetailText")).Text);
            // Sin Close(): la ventana no se mostró y, si este hilo creó la Application
            // compartida, cerrarla la apagaría para el resto de las pruebas WPF.
            return Task.CompletedTask;
        });
    }

    private static InvalidOperationException CreateThrownException(string message)
    {
        try
        {
            throw new InvalidOperationException(message);
        }
        catch (InvalidOperationException exception)
        {
            return exception;
        }
    }
}
