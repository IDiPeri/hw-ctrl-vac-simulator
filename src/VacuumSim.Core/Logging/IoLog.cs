using System.Text.Json;
using System.Text.Json.Serialization;
using VacuumSim.Core.Io;
using VacuumSim.Core.Model;
using VacuumSim.Core.Persistence;

namespace VacuumSim.Core.Logging;

public readonly record struct IoLogEntry(TimeSpan Time, string Tag, double Value);

internal sealed class HeaderLine
{
    public const string FormatName = "vacuum-io-log";
    public const int CurrentVersion = 1;
    public string Format { get; set; } = FormatName;
    public int LogVersion { get; set; } = CurrentVersion;
    public DateTime StartedUtc { get; set; }
    public JsonElement System { get; set; }
}

internal sealed class EntryLine
{
    /// <summary>Seconds since the start of the log.</summary>
    public double T { get; set; }
    /// <summary>Missing on the closing line, which only marks the end time.</summary>
    public string? Tag { get; set; }
    /// <summary>Written with full precision. Hardware can report NaN, so named literals are allowed.</summary>
    [JsonNumberHandling(JsonNumberHandling.AllowNamedFloatingPointLiterals)] public double V { get; set; }
}

/// <summary>
/// Records every change on a bus as JSON Lines: a header holding the system definition, the value of every
/// point at the start, then one line per change. Works with any <see cref="IIoBus"/>, real or simulated.
/// </summary>
public sealed class IoLogRecorder : IDisposable
{
    private readonly object _gate = new();
    private readonly IIoBus _bus;
    private readonly TextWriter _writer;
    private readonly Func<TimeSpan> _clock;
    private bool _disposed;

    /// <param name="clock">Time since the recording started. Must never go backwards.</param>
    public IoLogRecorder(TextWriter writer, IIoBus bus, SystemDefinition system, Func<TimeSpan> clock)
    {
        (_writer, _bus, _clock) = (writer, bus, clock);
        lock (_gate)
        {
            WriteLine(new HeaderLine
            {
                StartedUtc = DateTime.UtcNow,
                System = JsonSerializer.SerializeToElement(system, SystemDefinitionSerializer.Compact),
            });
            // Subscribed first, so a change made meanwhile on another thread waits for the lock and follows the snapshot.
            _bus.Changed += OnChanged;
            foreach (var p in bus.Points) WriteLine(new EntryLine { T = clock().TotalSeconds, Tag = p.Tag, V = bus.Read(p.Tag) });
        }
    }

    private void OnChanged(object? sender, IoChangedEventArgs e)
    {
        lock (_gate)
            if (!_disposed) WriteLine(new EntryLine { T = _clock().TotalSeconds, Tag = e.Point.Tag, V = e.Value });
    }

    private void WriteLine<T>(T line) => _writer.WriteLine(JsonSerializer.Serialize(line, SystemDefinitionSerializer.Compact));

    public void Flush() { lock (_gate) if (!_disposed) _writer.Flush(); }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _bus.Changed -= OnChanged;
            _disposed = true;
            using (_writer) WriteLine(new EntryLine { T = _clock().TotalSeconds });
        }
    }
}

/// <summary>A recording that can be queried at any time.</summary>
public sealed class IoLog
{
    private readonly Dictionary<string, List<IoLogEntry>> _byTag = [];

    private IoLog(SystemDefinition system, DateTime startedUtc, List<IoLogEntry> entries, TimeSpan duration)
    {
        (System, StartedUtc, Entries, Duration) = (system, startedUtc, entries, duration);
        foreach (var e in entries)
        {
            if (!_byTag.TryGetValue(e.Tag, out var list)) _byTag[e.Tag] = list = [];
            list.Add(e);
        }
    }

    public SystemDefinition System { get; }
    public DateTime StartedUtc { get; }
    public IReadOnlyList<IoLogEntry> Entries { get; }
    public TimeSpan Duration { get; }

    public static IoLog Load(string path)
    {
        // Shared access, so a log still being written can be opened.
        using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
        return Load(reader);
    }

    public static IoLog Load(TextReader reader)
    {
        HeaderLine? header;
        try { header = JsonSerializer.Deserialize<HeaderLine>(reader.ReadLine() ?? "", SystemDefinitionSerializer.Compact); }
        catch (JsonException e) { throw new InvalidDataException("The file is not an IO log.", e); }
        if (header?.Format != HeaderLine.FormatName || header.System.ValueKind != JsonValueKind.Object) throw new InvalidDataException("The file is not an IO log.");
        if (header.LogVersion > HeaderLine.CurrentVersion) throw new InvalidDataException($"IO log version {header.LogVersion} is newer than this application supports.");

        var system = SystemDefinitionSerializer.Deserialize(header.System.GetRawText());
        var known = IoMap.PointsOf(system).Select(p => p.Tag).ToHashSet();
        var entries = new List<IoLogEntry>();
        var end = TimeSpan.Zero;
        string? line = reader.ReadLine();
        for (int number = 2; line is not null; number++)
        {
            string? next = reader.ReadLine();
            EntryLine? e;
            try { e = JsonSerializer.Deserialize<EntryLine>(line, SystemDefinitionSerializer.Compact); }
            catch (JsonException) when (next is null) { break; } // cut off by a crash or power loss
            catch (JsonException x) { throw new InvalidDataException($"Line {number} of the IO log is damaged.", x); }
            var time = TimeSpan.FromTicks((long)Math.Round(e!.T * TimeSpan.TicksPerSecond));
            if (time < end) throw new InvalidDataException($"Line {number} of the IO log goes back in time.");
            end = time;
            if (e.Tag is not null)
            {
                if (!known.Contains(e.Tag)) throw new InvalidDataException($"Line {number} of the IO log uses the unknown tag '{e.Tag}'.");
                entries.Add(new(time, e.Tag, e.V));
            }
            line = next;
        }
        return new(system, header.StartedUtc, entries, end);
    }

    /// <summary>The value a point had at a time, including changes made exactly then.</summary>
    public double ValueAt(string tag, TimeSpan time)
    {
        if (!_byTag.TryGetValue(tag, out var list)) return 0;
        int count = CountUpTo(list, time);
        return count == 0 ? list[0].Value : list[count - 1].Value;
    }

    /// <summary>Number of entries at or before a time, i.e. the index of the first one after it.</summary>
    internal int IndexAfter(TimeSpan time) => CountUpTo(Entries, time);

    private static int CountUpTo(IReadOnlyList<IoLogEntry> list, TimeSpan time)
    {
        int low = 0, high = list.Count;
        while (low < high)
        {
            int mid = (low + high) / 2;
            if (list[mid].Time <= time) low = mid + 1; else high = mid;
        }
        return low;
    }
}
