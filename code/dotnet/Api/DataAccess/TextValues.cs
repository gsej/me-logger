namespace Api.DataAccess;

public static class TextValues
{
    /// <summary>Trims text, and turns empty or whitespace-only text into null so it is stored as NULL.</summary>
    public static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
