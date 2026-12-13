using System.Text.Json;

namespace Api.DataAccess;

/// <summary>Tags are short names, stored as a JSON array of strings.</summary>
public static class Tags
{
    public const int MaxLength = 50;

    /// <summary>
    /// Trims the names and drops blank ones and repeats (ignoring case, keeping the first
    /// spelling), keeping the order.
    /// </summary>
    public static List<string> Tidy(IEnumerable<string?>? names) =>
        (names ?? [])
        .Select(name => name?.Trim() ?? "")
        .Where(name => name != "")
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToList();

    /// <summary>An error message if any name is too long, otherwise null.</summary>
    public static string? Check(IEnumerable<string?>? names) =>
        (names ?? []).FirstOrDefault(name => name?.Trim().Length > MaxLength) is { } tooLong
            ? $"A tag can be at most {MaxLength} characters: '{tooLong.Trim()}'."
            : null;

    public static string ToJson(IEnumerable<string> names) => JsonSerializer.Serialize(Tidy(names));

    public static List<string> FromJson(string json) => JsonSerializer.Deserialize<List<string>>(json) ?? [];
}
