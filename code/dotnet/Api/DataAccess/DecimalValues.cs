using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Api.DataAccess;

/// <summary>
/// Optional decimals (quantities) stored as invariant-culture TEXT, with NULL for none. Written
/// with at most 2 decimal places and no trailing zeros, so 2 is stored as "2" and 2.50 as "2.5".
/// </summary>
public static class DecimalValues
{
    public static object ToDb(decimal? value) =>
        value is { } v ? v.ToString("0.##", CultureInfo.InvariantCulture) : DBNull.Value;

    public static decimal? FromDb(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : decimal.Parse(reader.GetString(ordinal), CultureInfo.InvariantCulture);
}
