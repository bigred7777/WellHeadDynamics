using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using WellheadDynamics.WellStrap.Lists;

namespace WellheadDynamics.WellStrap.Wells;

/// <summary>
/// Turns what was typed as "what failed" and "cause" on well events, before the two were picked
/// from lists, into list entries. Run for a tenant by every upgrade; an event already converted has
/// no text left, so running it again does nothing. Nothing typed is lost: text that matches no entry
/// becomes one, text too long for an entry's name is also put whole into the event's comments, and
/// so is text on an event that somehow has a pick already.
/// </summary>
public class FailureTextConversion : ITransientDependency
{
    public const string FailedLabel = "What failed, as typed: ";
    public const string CauseLabel = "Cause, as typed: ";

    private readonly IRepository<WellEvent, Guid> _events;
    private readonly IRepository<ListItem, Guid> _items;
    private readonly IGuidGenerator _guids;

    public FailureTextConversion(IRepository<WellEvent, Guid> events, IRepository<ListItem, Guid> items, IGuidGenerator guids)
    {
        _events = events;
        _items = items;
        _guids = guids;
    }

    /// <summary>Trimmed, with every run of spaces, tabs and line breaks made one space.</summary>
    public static string Tidy(string typed) => Regex.Replace(typed, @"\s+", " ").Trim();

    /// <summary>For the current tenant, which must be <paramref name="tenantId"/>. Returns how many events were changed.</summary>
    public virtual async Task<int> ConvertAsync(Guid tenantId)
    {
        var events = (await _events.GetListAsync(x => x.WhatFailedText != null || x.FailureCauseText != null))
            .OrderBy(x => x.Date).ThenBy(x => x.Id).ToList();
        if (events.Count == 0)
        {
            return 0;
        }

        var failed = await EntriesAsync(ListKind.FailedItem, tenantId);
        var causes = await EntriesAsync(ListKind.FailureCause, tenantId);
        foreach (var e in events)
        {
            var kept = new List<string>();
            var failedId = await EntryForAsync(failed, e.WhatFailedText, e.WhatFailedId, FailedLabel, kept);
            var causeId = await EntryForAsync(causes, e.FailureCauseText, e.FailureCauseId, CauseLabel, kept);
            e.MoveFailureTextTo(failedId, causeId, kept.Count == 0 ? null : WithKept(kept, e.Comments));
            await _events.UpdateAsync(e, autoSave: true);
        }

        return events.Count;
    }

    private sealed class Entries
    {
        public required ListKind Kind { get; init; }
        public required Guid TenantId { get; init; }
        public required Dictionary<string, Guid> ByName { get; init; }
        public int LastOrder { get; set; }
    }

    private async Task<Entries> EntriesAsync(ListKind kind, Guid tenantId)
    {
        var items = await _items.GetListAsync(x => x.Kind == kind);
        var byName = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in items.OrderBy(x => x.SortOrder).ThenBy(x => x.Name))
        {
            byName.TryAdd(Tidy(item.Name), item.Id);
        }

        return new Entries { Kind = kind, TenantId = tenantId, ByName = byName, LastOrder = items.Count == 0 ? 0 : items.Max(x => x.SortOrder) };
    }

    /// <summary>
    /// The entry the typed text becomes, making one if none has its name. Adds to
    /// <paramref name="kept"/> whatever must also go into the comments so that no words are lost.
    /// </summary>
    private async Task<Guid?> EntryForAsync(Entries entries, string? typed, Guid? picked, string label, List<string> kept)
    {
        if (typed.IsNullOrWhiteSpace())
        {
            return null;
        }

        var tidy = Tidy(typed!);
        if (picked != null)
        {
            // Not expected: nothing sets a pick while text is there. The pick stands and the words are kept.
            kept.Add(label + tidy);
            return null;
        }

        var name = tidy;
        if (name.Length > ListConsts.MaxNameLength)
        {
            kept.Add(label + tidy);
            name = name[..ListConsts.MaxNameLength].TrimEnd();
        }

        if (entries.ByName.TryGetValue(name, out var existing))
        {
            return existing;
        }

        // On the old events, and not offered for new ones until the tenant makes it active.
        entries.LastOrder += 10;
        var made = new ListItem(_guids.Create(), entries.Kind, name, entries.TenantId) { IsActive = false, SortOrder = entries.LastOrder };
        await _items.InsertAsync(made, autoSave: true);
        entries.ByName[name] = made.Id;
        return made.Id;
    }

    /// <summary>What was typed, whole, ahead of the comments; if there is not room for both, the comments give way at their end.</summary>
    private static string WithKept(List<string> kept, string? comments)
    {
        var text = string.Join("\n", kept);
        if (!comments.IsNullOrWhiteSpace())
        {
            text += "\n" + comments;
        }

        return text.Length <= WellConsts.MaxCommentsLength ? text : text[..WellConsts.MaxCommentsLength];
    }
}
