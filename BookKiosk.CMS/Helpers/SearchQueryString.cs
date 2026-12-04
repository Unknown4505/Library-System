using System.Globalization;
using System.Reflection;

namespace BookKiosk.CMS.Helpers;

public static class SearchQueryString
{
    public static string Build(object filters)
    {
        var pairs = new List<string>();
        foreach (var property in filters.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public))
        {
            var value = property.GetValue(filters);
            if (value is null) continue;

            var text = value switch
            {
                string stringValue when string.IsNullOrWhiteSpace(stringValue) => null,
                string stringValue => stringValue.Trim(),
                DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                DateTime dateTime => dateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                bool boolean => boolean.ToString().ToLowerInvariant(),
                Enum enumValue => Convert.ToInt32(enumValue, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture),
                IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
                _ => value.ToString()
            };

            if (string.IsNullOrWhiteSpace(text)) continue;
            pairs.Add($"{Uri.EscapeDataString(ToCamelCase(property.Name))}={Uri.EscapeDataString(text)}");
        }

        return string.Join("&", pairs);
    }

    private static string ToCamelCase(string value) =>
        string.IsNullOrEmpty(value) || char.IsLower(value[0])
            ? value
            : char.ToLowerInvariant(value[0]) + value[1..];
}
