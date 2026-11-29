using FlowProxy.Core.Models;
using FlowProxy.Core.Runner;
using Microsoft.Playwright;

namespace FlowProxy.Engine;

/// <summary>
/// Implements <see cref="IBrowserProvider"/> using <see cref="BrowserFactory"/> and <see cref="ContextFactory"/>.
/// </summary>
public sealed class PlaywrightBrowserProvider : IBrowserProvider
{
    private readonly BrowserFactory _browserFactory;
    private readonly Watchdog _watchdog;

    /// <summary>Initializes a new <see cref="PlaywrightBrowserProvider"/>.</summary>
    public PlaywrightBrowserProvider(BrowserFactory browserFactory, Watchdog watchdog)
    {
        _browserFactory = browserFactory;
        _watchdog = watchdog;
    }

    /// <inheritdoc />
    public async Task<IBrowserSession> CreateSessionAsync(
        ProxyEntry? proxy,
        Profile profile,
        EngineKind engine,
        bool headless,
        CancellationToken ct = default)
    {
        IBrowser browser = await _browserFactory.GetBrowserAsync(engine, headless, ct).ConfigureAwait(false);
        IBrowserContext context = await ContextFactory.CreateContextAsync(browser, proxy, profile, engine).ConfigureAwait(false);
        return new PlaywrightBrowserSession(context);
    }

    /// <inheritdoc />
    public async Task<string?> PickSelectorAsync(string url, CancellationToken ct = default)
    {
        IBrowser browser = await _browserFactory.GetBrowserAsync(EngineKind.A, headless: false, ct).ConfigureAwait(false);
        IBrowserContext context = await browser.NewContextAsync(new BrowserNewContextOptions
        {
            IgnoreHTTPSErrors = true
        }).ConfigureAwait(false);

        try
        {
            IPage page = await context.NewPageAsync().ConfigureAwait(false);
            var tcs = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
            using CancellationTokenRegistration reg = ct.Register(() => tcs.TrySetCanceled(ct));

            await page.ExposeFunctionAsync("__fpPickedSelector", (string selector) =>
            {
                tcs.TrySetResult(selector);
            }).ConfigureAwait(false);

            await page.AddInitScriptAsync("""
                (() => {
                    window.addEventListener('DOMContentLoaded', () => {
                        let lastEl = null;
                        document.addEventListener('mouseover', (e) => {
                            if (lastEl) lastEl.style.outline = '';
                            lastEl = e.target;
                            if (lastEl && lastEl.style) lastEl.style.outline = '2px solid #2563eb';
                        }, true);
                        document.addEventListener('click', (e) => {
                            e.preventDefault();
                            e.stopPropagation();
                            const el = e.target;
                            let sel = '';
                            if (el.id) {
                                sel = '#' + CSS.escape(el.id);
                            } else {
                                const parts = [];
                                let cur = el;
                                while (cur && cur.nodeType === 1 && cur.tagName.toLowerCase() !== 'html') {
                                    let part = cur.tagName.toLowerCase();
                                    if (cur.parentElement) {
                                        const siblings = Array.from(cur.parentElement.children).filter(c => c.tagName === cur.tagName);
                                        if (siblings.length > 1) {
                                            part += `:nth-of-type(${siblings.indexOf(cur) + 1})`;
                                        }
                                    }
                                    parts.unshift(part);
                                    cur = cur.parentElement;
                                }
                                sel = parts.join(' > ');
                            }
                            window.__fpPickedSelector(sel);
                        }, true);
                    });
                })();
                """).ConfigureAwait(false);

            await page.GotoAsync(url, new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded }).ConfigureAwait(false);
            return await tcs.Task.ConfigureAwait(false);
        }
        finally
        {
            await context.CloseAsync().ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async Task NotifyRunCompletedAsync(CancellationToken ct = default)
    {
        if (_watchdog.ShouldRecycleBrowser())
        {
            await _browserFactory.RecycleAsync(ct).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _browserFactory.DisposeAsync();

    private sealed class PlaywrightBrowserSession(IBrowserContext context) : IBrowserSession
    {
        public IBrowserContext Context { get; } = context;

        public ValueTask DisposeAsync() => Context.CloseAsync().AsValueTask();
    }
}

internal static class TaskExtensions
{
    public static ValueTask AsValueTask(this Task task) => new(task);
}
