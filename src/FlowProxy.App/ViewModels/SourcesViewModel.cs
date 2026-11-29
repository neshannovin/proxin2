using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FlowProxy.Core.Data;
using FlowProxy.Core.Events;
using FlowProxy.Core.Models;
using FlowProxy.Core.Pool;

namespace FlowProxy.App.ViewModels;

/// <summary>
/// ViewModel for managing proxy sources, manual paste ingestion, and immediate fetching.
/// </summary>
public sealed partial class SourcesViewModel : ObservableObject
{
    private readonly Db _db;
    private readonly SourceFetcher _fetcher;
    private readonly EventBus _eventBus;

    [ObservableProperty]
    private Source? _selectedSource;

    [ObservableProperty]
    private string _newName = string.Empty;

    [ObservableProperty]
    private string _newUrlOrPath = string.Empty;

    [ObservableProperty]
    private ProxyScheme _newScheme = ProxyScheme.Http;

    [ObservableProperty]
    private int _newIntervalMinutes = 30;

    [ObservableProperty]
    private string _manualPasteText = string.Empty;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private bool _isBusy;

    /// <summary>Configured proxy sources.</summary>
    public ObservableCollection<Source> Sources { get; } = [];

    /// <summary>Available schemes for UI binding.</summary>
    public IReadOnlyList<ProxyScheme> AvailableSchemes { get; } = Enum.GetValues<ProxyScheme>();

    /// <summary>Initializes a new <see cref="SourcesViewModel"/>.</summary>
    public SourcesViewModel(Db db, SourceFetcher fetcher, EventBus eventBus)
    {
        _db = db;
        _fetcher = fetcher;
        _eventBus = eventBus;
    }

    /// <summary>Loads sources from SQLite.</summary>
    [RelayCommand]
    public async Task LoadAsync()
    {
        List<Source> list = await _db.GetSourcesAsync();
        Sources.Clear();
        foreach (Source s in list)
        {
            Sources.Add(s);
        }
    }

    /// <summary>Adds or updates a source from the input form.</summary>
    [RelayCommand]
    public async Task AddOrUpdateSourceAsync()
    {
        if (string.IsNullOrWhiteSpace(NewName) || string.IsNullOrWhiteSpace(NewUrlOrPath))
        {
            StatusMessage = "نام و آدرس منبع الزامی است.";
            return;
        }

        var source = SelectedSource ?? new Source();
        source.Name = NewName.Trim();
        source.UrlOrPath = NewUrlOrPath.Trim();
        source.DefaultScheme = NewScheme;
        source.IntervalMinutes = Math.Max(1, NewIntervalMinutes);
        source.Enabled = true;

        await _db.UpsertSourceAsync(source);
        await LoadAsync();
        NewName = string.Empty;
        NewUrlOrPath = string.Empty;
        SelectedSource = null;
        StatusMessage = "منبع با موفقیت ذخیره شد.";
    }

    /// <summary>Deletes the selected source.</summary>
    [RelayCommand]
    public async Task DeleteSelectedAsync()
    {
        if (SelectedSource is null)
        {
            return;
        }
        await _db.DeleteSourceAsync(SelectedSource.Id);
        await LoadAsync();
        StatusMessage = "منبع حذف شد.";
    }

    /// <summary>Fetches all enabled sources immediately in the background.</summary>
    [RelayCommand]
    public async Task FetchAllNowAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        StatusMessage = "در حال دریافت پروکسی‌ها از منابع فعال...";
        try
        {
            int totalInserted = 0;
            foreach (Source src in Sources.Where(s => s.Enabled).ToList())
            {
                try
                {
                    IReadOnlyList<RawProxy> raw = await _fetcher.FetchAsync(src);
                    int inserted = await _db.InsertRawProxiesAsync(raw);
                    await _db.UpsertSourceAsync(src);
                    totalInserted += inserted;
                }
                catch
                {
                    await _db.UpsertSourceAsync(src);
                }
            }

            await LoadAsync();
            _eventBus.Publish(new PoolUpdatedEvent(totalInserted, 0));
            StatusMessage = $"دریافت کامل شد. {totalInserted} پروکسی جدید افزوده شد.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Ingests proxies pasted manually into the text box.</summary>
    [RelayCommand]
    public async Task IngestManualPasteAsync()
    {
        if (string.IsNullOrWhiteSpace(ManualPasteText))
        {
            return;
        }

        FetchSummary summary = _fetcher.ParseContent(ManualPasteText, NewScheme);
        int inserted = await _db.InsertRawProxiesAsync(summary.Accepted);
        ManualPasteText = string.Empty;
        _eventBus.Publish(new PoolUpdatedEvent(inserted, 0));
        StatusMessage = $"تعداد {inserted} پروکسی جدید از ورودی دستی ثبت شد (رد شده: {summary.TotalInspected - summary.Accepted.Count}).";
    }
}
