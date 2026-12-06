using System;
using System.Collections.Generic;

namespace CaliMods.Core;

/// <summary>A row of the "Cheat menu" page: [name] [amount field] [Add].</summary>
public sealed class CheatAction
{
    public string Name;
    public string Description;
    /// <summary>Runs with the typed amount (> 0); returns the confirmation shown under the row.</summary>
    public Func<int, string> Run;
    public int Max = 1000000;
    /// <summary>Text being edited (UI state).</summary>
    internal string EditText = "";
}

/// <summary>An on/off switch of the "Cheat menu" page (listed above the amount rows).</summary>
public sealed class CheatToggle
{
    public string Name;
    public string Description;
    public Func<bool> Get;
    public Action<bool> Set;
}

/// <summary>One row of a <see cref="CheatList"/>: [label] [button].</summary>
public sealed class CheatListEntry
{
    public string Label;
    /// <summary>Runs when the row's button is clicked; returns the confirmation.</summary>
    public Func<string> Run;
}

/// <summary>A titled list on the "Cheat menu" page (listed below the amount rows), e.g. "Spawn leaflet".</summary>
public sealed class CheatList
{
    public string Name;
    public string Description;
    public string ButtonText = "Spawn";
    /// <summary>Current rows (called while the page is drawn: cache inside if it's expensive).</summary>
    public Func<IList<CheatListEntry>> Entries;
    /// <summary>Shown instead of the rows when there are none.</summary>
    public string EmptyText = "Nothing to show.";
    internal bool Expanded;
}

/// <summary>Actions listed on the Custom Mods window's "Cheat menu" page (in registration order).</summary>
public static class CheatRegistry
{
    public static readonly List<CheatAction> All = new();
    public static readonly List<CheatToggle> Toggles = new();
    public static readonly List<CheatList> Lists = new();

    public static CheatList RegisterList(CheatList list)
    {
        Lists.Add(list);
        return list;
    }

    public static CheatToggle RegisterToggle(string name, string description, Func<bool> get, Action<bool> set)
    {
        var toggle = new CheatToggle { Name = name, Description = description, Get = get, Set = set };
        Toggles.Add(toggle);
        return toggle;
    }

    public static CheatAction Register(string name, string description, Func<int, string> run, int max = 1000000)
    {
        var action = new CheatAction { Name = name, Description = description, Run = run, Max = max };
        All.Add(action);
        return action;
    }
}
