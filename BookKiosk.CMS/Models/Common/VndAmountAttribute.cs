using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace BookKiosk.CMS.Models.Common;

// Applies only to the money fields whose forms submit invariant raw values.
public sealed class VndAmountAttribute : ModelBinderAttribute
{
    public VndAmountAttribute() : base(typeof(VndAmountModelBinder)) { }
}

public sealed class VndAmountModelBinder : IModelBinder
{
    public Task BindModelAsync(ModelBindingContext context)
    {
        var input = context.ValueProvider.GetValue(context.ModelName);
        if (input == ValueProviderResult.None) return Task.CompletedTask;
        context.ModelState.SetModelValue(context.ModelName, input);
        var text = input.FirstValue?.Trim() ?? "";
        if (text.Length == 0 && Nullable.GetUnderlyingType(context.ModelType) == typeof(decimal))
        {
            context.Result = ModelBindingResult.Success(null);
            return Task.CompletedTask;
        }
        if (text.Length <= 60 && Regex.IsMatch(text, @"^-?\d+(?:\.\d{1,28})?$") &&
            decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var value) &&
            Normalize(text) == Normalize(value.ToString("0.############################", CultureInfo.InvariantCulture)))
            context.Result = ModelBindingResult.Success(value);
        else
            context.ModelState.TryAddModelError(context.ModelName, "Số tiền không hợp lệ hoặc vượt giới hạn cho phép.");
        return Task.CompletedTask;
    }

    private static string Normalize(string text)
    {
        var negative = text.StartsWith('-');
        var parts = text.TrimStart('-').Split('.');
        var integer = parts[0].TrimStart('0');
        if (integer.Length == 0) integer = "0";
        var fraction = parts.Length == 2 ? parts[1].TrimEnd('0') : "";
        return (negative && (integer != "0" || fraction.Length > 0) ? "-" : "") + integer +
            (fraction.Length > 0 ? "." + fraction : "");
    }
}
