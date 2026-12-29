using System;
using System.Collections.Generic;
using System.Linq;

namespace WellheadDynamics.WellStrap.SignIn;

/// <summary>
/// Counts tries by network address, a minute at a time. The counts are kept in the site's memory:
/// they start again when the site does, and there is one site. An address's minute begins with its
/// first try and a refused try does not lengthen it.
/// </summary>
public sealed class SignInTriesLimiter
{
    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);

    private readonly int _perMinute;
    private readonly TimeProvider _time;
    private readonly Dictionary<string, (DateTimeOffset Began, int Tries)> _seen = new(StringComparer.Ordinal);
    private DateTimeOffset _swept;

    public SignInTriesLimiter(int perMinute, TimeProvider? time = null)
    {
        _perMinute = perMinute;
        _time = time ?? TimeProvider.System;
        _swept = _time.GetUtcNow();
    }

    /// <summary>How many addresses are being counted just now.</summary>
    public int Remembered
    {
        get
        {
            lock (_seen)
            {
                return _seen.Count;
            }
        }
    }

    /// <summary>Counts a try from this address. False when it is one too many for its minute.</summary>
    public bool Allow(string address)
    {
        var now = _time.GetUtcNow();
        lock (_seen)
        {
            Sweep(now);
            if (!_seen.TryGetValue(address, out var entry) || now - entry.Began >= Minute)
            {
                _seen[address] = (now, 1);
                return true;
            }

            if (entry.Tries >= _perMinute)
            {
                return false;
            }

            _seen[address] = (entry.Began, entry.Tries + 1);
            return true;
        }
    }

    /// <summary>Forgets addresses whose minute is over, once a minute, so the memory used stays small.</summary>
    private void Sweep(DateTimeOffset now)
    {
        if (now - _swept < Minute)
        {
            return;
        }

        foreach (var address in _seen.Where(x => now - x.Value.Began >= Minute).Select(x => x.Key).ToList())
        {
            _seen.Remove(address);
        }

        _swept = now;
    }
}
