using System.IO;
using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FlowProxy.Core.Data;
using FlowProxy.Core.Flow;
using FlowProxy.Core.Runner;
using Microsoft.Win32;

namespace FlowProxy.App.ViewModels;

/// <summary>
/// ViewModel for editing multi-stage flow templates, reordering steps, and launching the in-app selector picker.
/// </summary>
public sealed partial class FlowEditorViewModel : ObservableObject
{
    private readonly Db _db;
    private readonly IBrowserProvider _browserProvider;

    [ObservableProperty]
    private FlowTemplate _currentFlow = new()
    {
        Name = "جریان جدید",
        Engine = "B",
        Stages = [new FlowStage { Url = "https://example.com", Enabled = true }]
    };

    [ObservableProperty]
    private FlowStage? _selectedStage;

    [ObservableProperty]
    private FlowStep? _selectedStep;

    [ObservableProperty]
    private string _selectedStepPrimarySelector = string.Empty;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    /// <summary>Saved flows.</summary>
    public ObservableCollection<FlowTemplate> SavedFlows { get; } = [];

    /// <summary>Stages of the active flow.</summary>
    public ObservableCollection<FlowStage> Stages { get; } = [];

    /// <summary>Steps of the selected stage.</summary>
    public ObservableCollection<FlowStep> Steps { get; } = [];

    /// <summary>Available step types.</summary>
    public IReadOnlyList<string> StepTypes { get; } =
        ["click", "type", "hover", "wait", "waitFor", "waitGone", "scroll", "extract", "assert"];

    /// <summary>Available onFail actions.</summary>
    public IReadOnlyList<string> OnFailActions { get; } = ["abort", "skipStage", "continue"];

    /// <summary>Available engines.</summary>
    public IReadOnlyList<string> Engines { get; } = ["A", "B"];

    /// <summary>Initializes a new <see cref="FlowEditorViewModel"/>.</summary>
    public FlowEditorViewModel(Db db, IBrowserProvider browserProvider)
    {
        _db = db;
        _browserProvider = browserProvider;
        SyncStagesFromFlow();
    }

    partial void OnSelectedStageChanged(FlowStage? value)
    {
        Steps.Clear();
        if (value is not null)
        {
            foreach (FlowStep st in value.Steps)
            {
                Steps.Add(st);
            }
            SelectedStep = Steps.FirstOrDefault();
        }
    }

    partial void OnSelectedStepChanged(FlowStep? value)
    {
        SelectedStepPrimarySelector = value?.Selectors.FirstOrDefault() ?? string.Empty;
    }

    partial void OnSelectedStepPrimarySelectorChanged(string value)
    {
        if (SelectedStep is null)
        {
            return;
        }
        if (SelectedStep.Selectors.Count == 0)
        {
            SelectedStep.Selectors.Add(value);
        }
        else
        {
            SelectedStep.Selectors[0] = value;
        }
    }

    /// <summary>Loads saved flows from SQLite.</summary>
    [RelayCommand]
    public async Task LoadFlowsAsync()
    {
        List<FlowTemplate> list = await _db.GetFlowsAsync();
        SavedFlows.Clear();
        foreach (FlowTemplate f in list)
        {
            SavedFlows.Add(f);
        }
        if (SavedFlows.Count > 0)
        {
            SelectFlow(SavedFlows[0]);
        }
    }

    /// <summary>Selects a flow for editing.</summary>
    [RelayCommand]
    public void SelectFlow(FlowTemplate? flow)
    {
        if (flow is null)
        {
            return;
        }
        CurrentFlow = flow;
        SyncStagesFromFlow();
    }

    /// <summary>Adds a new stage to the flow.</summary>
    [RelayCommand]
    public void AddStage()
    {
        var stage = new FlowStage { Url = string.Empty, RelativeToPrevious = true, Enabled = true };
        CurrentFlow.Stages.Add(stage);
        Stages.Add(stage);
        SelectedStage = stage;
    }

    /// <summary>Adds a new step to the selected stage.</summary>
    [RelayCommand]
    public void AddStep()
    {
        if (SelectedStage is null)
        {
            return;
        }
        var step = new FlowStep { Type = "click", Selectors = ["a"] };
        SelectedStage.Steps.Add(step);
        Steps.Add(step);
        SelectedStep = step;
    }

    /// <summary>Moves the selected step up in execution order.</summary>
    [RelayCommand]
    public void MoveStepUp()
    {
        if (SelectedStage is null || SelectedStep is null)
        {
            return;
        }
        int idx = SelectedStage.Steps.IndexOf(SelectedStep);
        if (idx <= 0)
        {
            return;
        }
        SelectedStage.Steps.RemoveAt(idx);
        SelectedStage.Steps.Insert(idx - 1, SelectedStep);
        Steps.Move(idx, idx - 1);
    }

    /// <summary>Moves the selected step down in execution order.</summary>
    [RelayCommand]
    public void MoveStepDown()
    {
        if (SelectedStage is null || SelectedStep is null)
        {
            return;
        }
        int idx = SelectedStage.Steps.IndexOf(SelectedStep);
        if (idx < 0 || idx >= SelectedStage.Steps.Count - 1)
        {
            return;
        }
        SelectedStage.Steps.RemoveAt(idx);
        SelectedStage.Steps.Insert(idx + 1, SelectedStep);
        Steps.Move(idx, idx + 1);
    }

    /// <summary>Opens the in-app browser picker to capture an element selector.</summary>
    [RelayCommand]
    public async Task PickSelectorFromBrowserAsync(string? url)
    {
        string targetUrl = string.IsNullOrWhiteSpace(url) ? (SelectedStage?.Url ?? "https://example.com") : url;
        if (!Uri.TryCreate(targetUrl, UriKind.Absolute, out _))
        {
            targetUrl = "https://example.com";
        }

        StatusMessage = "مرورگر انتخابگر باز شد؛ روی المان مورد نظر کلیک کنید...";
        try
        {
            string? picked = await _browserProvider.PickSelectorAsync(targetUrl);
            if (!string.IsNullOrWhiteSpace(picked))
            {
                SelectedStepPrimarySelector = picked;
                StatusMessage = $"انتخابگر ثبت شد: {picked}";
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"خطا در انتخابگر: {ex.Message}";
        }
    }

    /// <summary>Validates and saves the current flow to SQLite.</summary>
    [RelayCommand]
    public async Task SaveFlowAsync()
    {
        IReadOnlyList<string> errors = CurrentFlow.Validate();
        if (errors.Count > 0)
        {
            StatusMessage = string.Join(" | ", errors);
            return;
        }
        await _db.SaveFlowAsync(CurrentFlow);
        await LoadFlowsAsync();
        StatusMessage = "جریان با موفقیت ذخیره شد.";
    }

    /// <summary>Exports the current flow as a .fpflow file.</summary>
    [RelayCommand]
    public async Task ExportFpFlowAsync()
    {
        var dlg = new SaveFileDialog
        {
            Filter = "FlowProxy Flow (*.fpflow)|*.fpflow",
            FileName = $"{CurrentFlow.Name}.fpflow"
        };
        if (dlg.ShowDialog() == true)
        {
            string json = JsonSerializer.Serialize(CurrentFlow, FlowJson.Options);
            await File.WriteAllTextAsync(dlg.FileName, json);
            StatusMessage = "فایل .fpflow ذخیره شد.";
        }
    }

    private void SyncStagesFromFlow()
    {
        Stages.Clear();
        foreach (FlowStage s in CurrentFlow.Stages)
        {
            Stages.Add(s);
        }
        SelectedStage = Stages.FirstOrDefault();
    }
}
