using System.Text.Json;
using FlowProxy.Core.Flow;
using FlowProxy.Core.Models;

namespace FlowProxy.Core.Data;

/// <summary>
/// Seeds default proxy sources and sample flow templates when the database is empty.
/// </summary>
public static class SeedData
{
    /// <summary>Seeds initial sources and flows from the bundled resources directory if absent.</summary>
    public static async Task EnsureSeededAsync(Db db, CancellationToken ct = default)
    {
        List<Source> existingSources = await db.GetSourcesAsync(ct).ConfigureAwait(false);
        if (existingSources.Count == 0)
        {
            string? sourcesPath = FindResourceFile("seed_sources.json");
            if (sourcesPath is not null)
            {
                string json = await File.ReadAllTextAsync(sourcesPath, ct).ConfigureAwait(false);
                List<Source>? seeds = JsonSerializer.Deserialize<List<Source>>(json, FlowJson.Options);
                if (seeds is not null)
                {
                    foreach (Source s in seeds)
                    {
                        await db.UpsertSourceAsync(s, ct).ConfigureAwait(false);
                    }
                }
            }
        }

        List<FlowTemplate> existingFlows = await db.GetFlowsAsync(ct).ConfigureAwait(false);
        if (existingFlows.Count == 0)
        {
            string? flowsPath = FindResourceFile("seed_flows.json");
            if (flowsPath is not null)
            {
                string json = await File.ReadAllTextAsync(flowsPath, ct).ConfigureAwait(false);
                List<FlowTemplate>? flows = JsonSerializer.Deserialize<List<FlowTemplate>>(json, FlowJson.Options);
                if (flows is not null)
                {
                    foreach (FlowTemplate f in flows)
                    {
                        await db.SaveFlowAsync(f, ct).ConfigureAwait(false);
                    }
                }
            }
        }
    }

    private static string? FindResourceFile(string fileName)
    {
        string baseDir = AppContext.BaseDirectory;
        string[] candidates =
        [
            Path.Combine(baseDir, "resources", fileName),
            Path.Combine(baseDir, fileName),
            Path.Combine(Directory.GetCurrentDirectory(), "resources", fileName)
        ];
        return candidates.FirstOrDefault(File.Exists);
    }
}
