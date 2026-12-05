using System;
using System.Collections.Generic;

namespace CaliMods.Core;

/// <summary>
/// An exception thrown by a Harmony prefix/postfix propagates into the game method it patches
/// (e.g. the interaction code), which can break the game. Patch bodies that run during gameplay go
/// through <see cref="Run"/> (not named "Safe": the game has a global Safe class): errors are swallowed and logged once per patch (plus a count every 100).
/// </summary>
internal static class PatchGuard
{
    private static readonly Dictionary<string, int> Errors = new();

    internal delegate void RefAction<T>(ref T value);

    internal static void Run(string where, Action body)
    {
        try { body(); }
        catch (Exception e) { Report(where, e); }
    }

    internal static void Run<T>(string where, ref T value, RefAction<T> body)
    {
        try { body(ref value); }
        catch (Exception e) { Report(where, e); }
    }

    private static void Report(string where, Exception e)
    {
        Errors.TryGetValue(where, out int n);
        Errors[where] = ++n;
        if (n == 1)
            Plugin.Log.LogError($"{where} failed (skipped, the game continues): {e}");
        else if (n % 100 == 0)
            Plugin.Log.LogWarning($"{where} failed {n} times so far (last: {e.GetType().Name}: {e.Message})");
    }
}
