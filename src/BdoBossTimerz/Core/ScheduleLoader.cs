using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace BdoBossTimerz.Core;

/// <summary>Loads and validates the schedule (schedule.json).</summary>
public static class ScheduleLoader
{
    internal const string ResourceName = "BdoBossTimerz.Data.schedule.json";
    internal const string FileName = "schedule.json";

    private static readonly string[] DayNames = Enum.GetNames<DayOfWeek>(); // index = DayOfWeek value
    private static readonly DayOfWeek[] AllDays = Enum.GetValues<DayOfWeek>();

    /// <summary>"schedule.json" next to the exe, otherwise the embedded resource.</summary>
    public static Schedule LoadDefault() => LoadDefault(AppContext.BaseDirectory, typeof(ScheduleLoader).Assembly);

    internal static Schedule LoadDefault(string baseDirectory, Assembly resourceAssembly)
    {
        string path = Path.Combine(baseDirectory, FileName);
        try
        {
            if (File.Exists(path))
                return Parse(File.ReadAllText(path));

            using Stream? stream = resourceAssembly.GetManifestResourceStream(ResourceName);
            if (stream is null)
                throw new ScheduleException("No schedule found: there is no 'schedule.json' next to the app and none embedded.");
            using var reader = new StreamReader(stream);
            return Parse(reader.ReadToEnd());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ScheduleException($"Could not read the schedule: {ex.Message}");
        }
    }

    /// <summary>Reads and validates a schedule. Throws <see cref="ScheduleException"/> on any error.</summary>
    public static Schedule Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            throw new ScheduleException("The schedule is empty.");
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json,
                new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            return Read(doc.RootElement);
        }
        catch (JsonException ex)
        {
            throw new ScheduleException($"The schedule is not valid JSON (line {ex.LineNumber + 1}): {ex.Message}");
        }
        catch (ScheduleException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new ScheduleException($"Could not read the schedule: {ex.Message}");
        }
    }

    private static Schedule Read(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
            throw new ScheduleException("The schedule must be a JSON object.");

        string region = Str(root, "region", "");
        string tzId = Str(root, "timeZone", "");
        TimeZoneInfo tz;
        try
        {
            tz = TimeZoneInfo.FindSystemTimeZoneById(tzId);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            throw new ScheduleException($"Field 'timeZone': unknown time zone '{tzId}'.");
        }
        DateOnly updated = Date(root, "updated", "");

        var bosses = new Dictionary<string, BossInfo>(StringComparer.Ordinal);
        int i = 0;
        foreach (JsonElement b in Arr(root, "bosses", "", required: true))
        {
            string at = $"bosses[{i++}]";
            string id = Str(b, "id", at);
            if (!bosses.TryAdd(id, new BossInfo(id, Str(b, "name", at))))
                throw new ScheduleException($"Field '{at}.id': duplicate boss id '{id}'.");
        }

        var slots = new List<Slot>();
        i = 0;
        foreach (JsonElement s in Arr(root, "slots", "", required: true))
        {
            string at = $"slots[{i++}]";
            string dayText = Str(s, "day", at);
            int day = Array.IndexOf(DayNames, dayText);
            if (day < 0)
                throw new ScheduleException($"Field '{at}.day': unknown weekday '{dayText}' (expected e.g. 'Monday').");
            slots.Add(new Slot((DayOfWeek)day, Time(Str(s, "time", at), $"{at}.time"), BossIds(s, at, bosses)));
        }

        var events = new List<EventDef>();
        i = 0;
        foreach (JsonElement e in Arr(root, "events", "", required: false))
        {
            string at = $"events[{i++}]";
            string id = Str(e, "id", at);
            string name = Str(e, "name", at);
            DateOnly from = Date(e, "validFrom", at);
            DateOnly to = Date(e, "validTo", at);
            if (to < from)
                throw new ScheduleException($"Field '{at}.validTo': {to:yyyy-MM-dd} is before validFrom {from:yyyy-MM-dd}.");
            IReadOnlyList<string> ids = BossIds(e, at, bosses);

            var days = new List<DayOfWeek>();
            List<string> dayTexts = StrList(e, "days", at);
            for (int j = 0; j < dayTexts.Count; j++)
            {
                if (dayTexts[j] == "Daily") { days.AddRange(AllDays); continue; }
                int day = Array.IndexOf(DayNames, dayTexts[j]);
                if (day < 0)
                    throw new ScheduleException($"Field '{at}.days[{j}]': unknown weekday '{dayTexts[j]}' (expected e.g. 'Monday' or 'Daily').");
                days.Add((DayOfWeek)day);
            }

            List<string> timeTexts = StrList(e, "times", at);
            var times = new List<TimeOnly>(timeTexts.Count);
            for (int j = 0; j < timeTexts.Count; j++)
                times.Add(Time(timeTexts[j], $"{at}.times[{j}]"));

            string? note = e.TryGetProperty("note", out JsonElement n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null;
            events.Add(new EventDef(id, name, from, to, ids, days.Distinct().ToList(), times, note));
        }

        return new Schedule(region, tz, updated, bosses, slots, events);
    }

    private static string Field(string path, string name) => path.Length == 0 ? name : $"{path}.{name}";

    private static string Str(JsonElement obj, string name, string path)
    {
        if (obj.ValueKind != JsonValueKind.Object)
            throw new ScheduleException($"Entry '{path}' must be an object.");
        if (!obj.TryGetProperty(name, out JsonElement v) || v.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(v.GetString()))
            throw new ScheduleException($"Field '{Field(path, name)}' is missing or not a string.");
        return v.GetString()!;
    }

    private static IEnumerable<JsonElement> Arr(JsonElement obj, string name, string path, bool required)
    {
        if (!obj.TryGetProperty(name, out JsonElement v) || v.ValueKind == JsonValueKind.Null)
        {
            if (required) throw new ScheduleException($"Field '{Field(path, name)}' is missing.");
            return [];
        }
        if (v.ValueKind != JsonValueKind.Array)
            throw new ScheduleException($"Field '{Field(path, name)}' must be an array.");
        return v.EnumerateArray();
    }

    private static List<string> StrList(JsonElement obj, string name, string path)
    {
        var list = new List<string>();
        int j = 0;
        foreach (JsonElement v in Arr(obj, name, path, required: true))
        {
            if (v.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(v.GetString()))
                throw new ScheduleException($"Field '{Field(path, name)}[{j}]' is not a string.");
            list.Add(v.GetString()!);
            j++;
        }
        if (list.Count == 0)
            throw new ScheduleException($"Field '{Field(path, name)}' must not be empty.");
        return list;
    }

    private static IReadOnlyList<string> BossIds(JsonElement obj, string path, Dictionary<string, BossInfo> bosses)
    {
        List<string> ids = StrList(obj, "bosses", path);
        for (int j = 0; j < ids.Count; j++)
            if (!bosses.ContainsKey(ids[j]))
                throw new ScheduleException($"Field '{path}.bosses[{j}]': unknown boss id '{ids[j]}'.");
        return ids;
    }

    private static TimeOnly Time(string text, string field)
    {
        if (!TimeOnly.TryParseExact(text, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out TimeOnly t))
            throw new ScheduleException($"Field '{field}': invalid time '{text}' (expected HH:mm).");
        return t;
    }

    private static DateOnly Date(JsonElement obj, string name, string path)
    {
        string text = Str(obj, name, path);
        if (!DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly d))
            throw new ScheduleException($"Field '{Field(path, name)}': invalid date '{text}' (expected yyyy-MM-dd).");
        return d;
    }
}
