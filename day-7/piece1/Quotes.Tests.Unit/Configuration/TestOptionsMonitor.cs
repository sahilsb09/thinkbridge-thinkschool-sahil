using Microsoft.Extensions.Options;

namespace Quotes.Tests.Unit.Configuration;

// A hand-controlled IOptionsMonitor for unit tests: Change() plays the part of
// an edited appsettings.json, updating CurrentValue and firing OnChange.
public sealed class TestOptionsMonitor<T>(T initial) : IOptionsMonitor<T>
{
    private readonly List<Action<T, string?>> _listeners = [];

    public T CurrentValue { get; private set; } = initial;

    public T Get(string? name) => CurrentValue;

    public IDisposable OnChange(Action<T, string?> listener)
    {
        _listeners.Add(listener);
        return new Subscription(() => _listeners.Remove(listener));
    }

    public void Change(T value)
    {
        CurrentValue = value;
        foreach (var listener in _listeners.ToList())
            listener(value, Options.DefaultName);
    }

    private sealed class Subscription(Action unsubscribe) : IDisposable
    {
        public void Dispose() => unsubscribe();
    }
}
