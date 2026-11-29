using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace FlowProxy.App.ViewModels;

/// <summary>
/// Root navigation ViewModel hosting the 7 application views.
/// </summary>
public sealed partial class MainViewModel : ObservableObject
{
    [ObservableProperty]
    private object? _currentViewModel;

    [ObservableProperty]
    private string _activeNavKey = "Sources";

    /// <summary>Sources ViewModel.</summary>
    public SourcesViewModel Sources { get; }
    /// <summary>Pool ViewModel.</summary>
    public PoolViewModel Pool { get; }
    /// <summary>Flow Editor ViewModel.</summary>
    public FlowEditorViewModel FlowEditor { get; }
    /// <summary>Run ViewModel.</summary>
    public RunViewModel Run { get; }
    /// <summary>Results ViewModel.</summary>
    public ResultsViewModel Results { get; }
    /// <summary>Settings ViewModel.</summary>
    public SettingsViewModel Settings { get; }
    /// <summary>Logs ViewModel.</summary>
    public LogsViewModel Logs { get; }

    /// <summary>Initializes a new <see cref="MainViewModel"/>.</summary>
    public MainViewModel(
        SourcesViewModel sources,
        PoolViewModel pool,
        FlowEditorViewModel flowEditor,
        RunViewModel run,
        ResultsViewModel results,
        SettingsViewModel settings,
        LogsViewModel logs)
    {
        Sources = sources;
        Pool = pool;
        FlowEditor = flowEditor;
        Run = run;
        Results = results;
        Settings = settings;
        Logs = logs;
        CurrentViewModel = Sources;
    }

    /// <summary>Navigates to the specified view key.</summary>
    [RelayCommand]
    public async Task NavigateAsync(string key)
    {
        ActiveNavKey = key;
        switch (key)
        {
            case "Sources":
                CurrentViewModel = Sources;
                await Sources.LoadAsync();
                break;
            case "Pool":
                CurrentViewModel = Pool;
                await Pool.RefreshAsync();
                break;
            case "FlowEditor":
                CurrentViewModel = FlowEditor;
                await FlowEditor.LoadFlowsAsync();
                break;
            case "Run":
                CurrentViewModel = Run;
                await Run.LoadFlowsAsync();
                break;
            case "Results":
                CurrentViewModel = Results;
                await Results.RefreshAsync();
                break;
            case "Settings":
                CurrentViewModel = Settings;
                break;
            case "Logs":
                CurrentViewModel = Logs;
                break;
        }
    }
}
