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
    // Keep the server contract aligned with money-input.js, which transports
    // non-negative integer amounts that are safe JavaScript integers.
    private const decimal MaxCanonicalValue = 9_007_199_254_740_991m;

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
        if (text.Length <= 16 && Regex.IsMatch(text, @"\A[0-9]+\z", RegexOptions.CultureInvariant) &&
            decimal.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) &&
            value <= MaxCanonicalValue)
            context.Result = ModelBindingResult.Success(value);
        else
            context.ModelState.TryAddModelError(context.ModelName, "Số tiền không hợp lệ hoặc vượt giới hạn cho phép.");
        return Task.CompletedTask;
    }
}
