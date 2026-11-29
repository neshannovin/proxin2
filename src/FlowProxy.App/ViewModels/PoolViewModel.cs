using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FlowProxy.Core.Data;
using FlowProxy.Core.Events;
using FlowProxy.Core.Models;
using FlowProxy.Core.Pool;

namespace FlowProxy.App.ViewModels;

/// <summary>
/// ViewModel for filtering, testing, scoring, and managing the proxy pool.
/// </summary>
public sealed partial class PoolViewModel : ObservableObject
{
    private readonly Db _db;
    private readonly Validator _validator;
    private readonly Lifecycle _lifecycle;
    private readonly EventBus _eventBus;
    private CancellationTokenSource? _testCts;

    [ObservableProperty]
    private string _countryFilter = string.Empty;

    [ObservableProperty]
    private string _selectedAsnType = "همه";

    [ObservableProperty]
    private string _selectedProtocol = "همه";

    [ObservableProperty]
    private int _maxLatencyMs = 3000;

    [ObservableProperty]
    private int _minScore;

    [ObservableProperty]
    private int _pageSize = 500;

    [ObservableProperty]
    private int _totalCount;

    [ObservableProperty]
    private int _readyCount;

    [ObservableProperty]
    private bool _isTesting;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    /// <summary>Filtered proxies displayed in the DataGrid.</summary>
    public ObservableCollection<ProxyEntry> Proxies { get; } = [];

    /// <summary>ASN filter choices.</summary>
    public IReadOnlyList<string> AsnTypeChoices { get; } = ["همه", "Mobile", "Isp", "Datacenter", "Unknown"];

    /// <summary>Protocol filter choices.</summary>
    public IReadOnlyList<string> ProtocolChoices { get; } = ["همه", "Http", "Https", "Socks4", "Socks5"];

    /// <summary>Page size choices.</summary>
    public IReadOnlyList<int> PageSizeChoices { get; } = [100, 250, 500, 1000, 5000];

    /// <summary>Initializes a new <see cref="PoolViewModel"/>.</summary>
    public PoolViewModel(Db db, Validator validator, Lifecycle lifecycle, EventBus eventBus)
    {
        _db = db;
        _validator = validator;
        _lifecycle = lifecycle;
        _eventBus = eventBus;
    }

    /// <summary>Loads and filters proxies from SQLite.</summary>
    [RelayCommand]
    public async Task RefreshAsync()
    {
        List<ProxyEntry> all = await _db.GetProxiesAsync(null, 50000);
        TotalCount = all.Count;
        ReadyCount = all.Count(p => p.State == ProxyState.Ready);

        IEnumerable<ProxyEntry> query = all;
        if (!string.IsNullOrWhiteSpace(CountryFilter))
        {
            string cc = CountryFilter.Trim();
            query = query.Where(p => p.Country.Contains(cc, StringComparison.OrdinalIgnoreCase));
        }

        if (SelectedAsnType != "همه" && Enum.TryParse<AsnType>(SelectedAsnType, true, out AsnType asnType))
        {
            query = query.Where(p => p.AsnType == asnType);
        }

        if (SelectedProtocol != "همه" && Enum.TryParse<ProxyScheme>(SelectedProtocol, true, out ProxyScheme scheme))
        {
            query = query.Where(p => p.Scheme == scheme);
        }

        query = query.Where(p => p.LatencyMs <= MaxLatencyMs && p.Score >= MinScore).Take(PageSize);

        Proxies.Clear();
        foreach (ProxyEntry p in query)
        {
            Proxies.Add(p);
        }
    }

    /// <summary>Validates and scores all visible or untested proxies concurrently.</summary>
    [RelayCommand]
    public async Task BulkTestAsync()
    {
        if (IsTesting)
        {
            _testCts?.Cancel();
            return;
        }

        IsTesting = true;
        _testCts = new CancellationTokenSource();
        StatusMessage = "در حال تست ۶ مرحله‌ای پروکسی‌ها...";
        try
        {
            List<ProxyEntry> targets = Proxies.ToList();
            int tested = 0;
            await Parallel.ForEachAsync(targets, new ParallelOptions
            {
                MaxDegreeOfParallelism = 20,
                CancellationToken = _testCts.Token
            }, async (proxy, ct) =>
            {
                proxy.State = ProxyState.Testing;
                ValidationReport report = await _validator.ValidateAsync(proxy, ct);
                _lifecycle.ApplyValidation(proxy, report);
                await _db.UpdateProxyAsync(proxy, ct);
                int count = Interlocked.Increment(ref tested);
                if (count % 10 == 0)
                {
                    StatusMessage = $"تست شده: {count} از {targets.Count}";
                }
            });

            await RefreshAsync();
            _eventBus.Publish(new PoolUpdatedEvent(TotalCount, ReadyCount));
            StatusMessage = $"تست کامل شد. آماده به کار: {ReadyCount}";
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "تست متوقف شد.";
        }
        finally
        {
            IsTesting = false;
        }
    }

    /// <summary>Deletes all dead and burned proxies from the pool.</summary>
    [RelayCommand]
    public async Task DeleteDeadAndBurnedAsync()
    {
        List<ProxyEntry> all = await _db.GetProxiesAsync(null, 50000);
        List<long> toDelete = all.Where(p => p.State is ProxyState.Dead or ProxyState.Burned).Select(p => p.Id).ToList();
        await _db.DeleteProxiesAsync(toDelete);
        await RefreshAsync();
        StatusMessage = $"تعداد {toDelete.Count} پروکسی غیرفعال حذف شد.";
    }
}
