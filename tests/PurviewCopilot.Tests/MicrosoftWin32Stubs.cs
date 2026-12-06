// DeploymentViewModel's export/import methods use these WPF dialogs. The test project compiles the
// view model on Linux without WPF, so the dialog surface is stubbed; the plan-build path under test
// never opens a dialog.
namespace Microsoft.Win32;

public sealed class SaveFileDialog
{
    public string Filter { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public bool? ShowDialog() => false;
}

public sealed class OpenFileDialog
{
    public string Filter { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public bool? ShowDialog() => false;
}
