using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// ARC-04 claims MVVM with observable view models, relay commands and no code-behind logic.
/// These tests read the UI source on this host: they prove the structure without rendering a
/// WPF window, which remains a Windows check.
/// </summary>
public class MvvmTests
{
    private static readonly string[] ObservableFile = { "ObservableObject.cs" };
    private static readonly string Root = FindRepositoryRoot();
    private static readonly string Ui = Path.Combine("src", "PurviewCopilot.UI");
    private static readonly string Views = Path.Combine(Ui, "Views");
    private static readonly string ViewModels = Path.Combine(Ui, "ViewModels");

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PurviewGovernanceCopilot.sln")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory!.FullName;
    }

    private static string[] ViewModelFiles() => Directory.GetFiles(Path.Combine(Root, ViewModels), "*.cs");
    private static string[] ViewFiles() => Directory.GetFiles(Path.Combine(Root, Views), "*.xaml.cs");

    [Fact]
    public void EveryViewModelUsesTheMvvmBase()
    {
        foreach (var file in ViewModelFiles())
        {
            var text = File.ReadAllText(file);
            var declaration = text.Split('\n')
                .FirstOrDefault(line => line.Contains("class ", StringComparison.Ordinal) &&
                                        line.Contains("ViewModel", StringComparison.Ordinal));

            Assert.True(declaration is not null, $"{Path.GetFileName(file)} declares no class.");
            Assert.True(
                declaration!.Contains(": PageViewModel", StringComparison.Ordinal) ||
                declaration.Contains(": ObservableObject", StringComparison.Ordinal),
                $"{Path.GetFileName(file)} does not derive from PageViewModel or ObservableObject: {declaration.Trim()}");

            Assert.DoesNotContain("INotifyPropertyChanged", text);
        }
    }

    [Fact]
    public void CommandsAreBuiltFromTheRelayTypes()
    {
        foreach (var file in ViewModelFiles())
        {
            var text = File.ReadAllText(file);
            var commandProperties = text.Split('\n')
                .Count(line => line.Contains("ICommand ", StringComparison.Ordinal) && line.Contains(" { get;", StringComparison.Ordinal));

            if (commandProperties == 0) continue;

            foreach (var line in text.Split('\n'))
            {
                var trimmed = line.Trim();
                if (trimmed.Contains("= new ", StringComparison.Ordinal) &&
                    (trimmed.Contains("Command = new ", StringComparison.Ordinal) ||
                     trimmed.Contains("Command { get; } = new ", StringComparison.Ordinal)))
                {
                    Assert.True(
                        trimmed.Contains("new RelayCommand", StringComparison.Ordinal) ||
                        trimmed.Contains("new AsyncRelayCommand", StringComparison.Ordinal),
                        $"{Path.GetFileName(file)} assigns a command outside the relay helpers: {trimmed}");
                }
            }
        }

        var implementations = Directory.GetFiles(Path.Combine(Root, Ui), "*.cs", SearchOption.AllDirectories)
            .Where(file => File.ReadAllText(file).Contains(": ICommand", StringComparison.Ordinal))
            .Select(file => Path.GetFileName(file))
            .ToList();

        Assert.Equal(ObservableFile, implementations.Distinct().OrderBy(n => n));
    }

    [Fact]
    public void ViewsHaveNoCodeBehindLogic()
    {
        foreach (var file in ViewFiles())
        {
            var code = File.ReadAllLines(file)
                .Select(line => line.Trim())
                .Where(line => line.Length > 0)
                .Where(line => !line.StartsWith("using ", StringComparison.Ordinal))
                .Where(line => !line.StartsWith("namespace ", StringComparison.Ordinal))
                .Where(line => !line.StartsWith("//", StringComparison.Ordinal))
                .Where(line => line is not "{" and not "}")
                .ToList();

            Assert.True(code.Count <= 3, $"{Path.GetFileName(file)} contains logic beyond the initializer: {string.Join(" | ", code)}");
            Assert.Contains(code, line => line.Contains("InitializeComponent()", StringComparison.Ordinal));
            Assert.DoesNotContain(code, line => line.Contains("private ", StringComparison.Ordinal));
            Assert.DoesNotContain(code, line => line.Contains("void ", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void EveryViewHasAViewModelAndIsRegisteredInTheShell()
    {
        var app = File.ReadAllText(Path.Combine(Root, Ui, "App.xaml.cs"));

        Assert.Equal(12, ViewFiles().Length);

        foreach (var view in ViewFiles())
        {
            var name = Path.GetFileNameWithoutExtension(Path.GetFileNameWithoutExtension(view));
            var stem = name.EndsWith("View", StringComparison.Ordinal) ? name[..^4] : name;
            var viewModel = stem + "ViewModel";
            Assert.True(File.Exists(Path.Combine(Root, ViewModels, viewModel + ".cs")),
                $"{name} has no {viewModel}.");
            Assert.Contains($"new {viewModel}(", app);
        }
    }
}
