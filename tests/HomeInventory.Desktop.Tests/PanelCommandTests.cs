using HomeInventory.Desktop.Mvvm;
using HomeInventory.Desktop.Views;
using Xunit;

namespace HomeInventory.Desktop.Tests;

/// <summary>
/// Piezas de los paneles desplegables: el botón que abre un panel debe seguir
/// activo mientras el panel está abierto (el segundo clic lo cierra) y la
/// cuenta muestra las iniciales del usuario.
/// </summary>
public sealed class PanelCommandTests
{
    [Fact]
    public async Task AsyncRelayCommand_AllowingConcurrentRuns_StaysEnabledWhileRunning()
    {
        var panel_closed = new TaskCompletionSource();
        var runs = 0;
        var command = new AsyncRelayCommand(
            async () =>
            {
                runs++;
                if (runs == 1)
                {
                    await panel_closed.Task;
                }
            },
            allow_concurrent_executions: true);

        var first_run = command.ExecuteAsync();

        Assert.True(command.CanExecute(null));
        await command.ExecuteAsync();
        Assert.Equal(2, runs);

        panel_closed.SetResult();
        await first_run;
    }

    [Fact]
    public async Task AsyncRelayCommand_ByDefault_BlocksWhileRunning()
    {
        var release = new TaskCompletionSource();
        var command = new AsyncRelayCommand(() => release.Task);

        var run = command.ExecuteAsync();

        Assert.False(command.CanExecute(null));
        release.SetResult();
        await run;
        Assert.True(command.CanExecute(null));
    }

    [Theory]
    [InlineData("Ana López", "AL")]
    [InlineData("bruno", "B")]
    [InlineData("  María  José  Pérez ", "MJ")]
    [InlineData("", "?")]
    public void AccountPanel_BuildsTheInitials(string display_name, string expected) =>
        Assert.Equal(expected, AccountPanel.BuildInitials(display_name));
}
