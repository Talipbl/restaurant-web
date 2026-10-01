using System;
using System.Globalization;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Restaurant.Web.ModelBinding;

/// <summary>
/// HTML5 "number" inputs always submit values with a period as the decimal separator,
/// regardless of the page's display culture. Under a non-en-US request culture (e.g. "tr"),
/// the default model binder parses form values using the current culture, where "." is the
/// thousands separator — so "1.00" is misread as 100. This binder parses decimal/double/float
/// values using invariant culture first (matching what the browser actually sends), falling
/// back to the request culture for values that were genuinely typed/formatted that way.
/// </summary>
public class InvariantNumberModelBinderProvider : IModelBinderProvider
{
    public IModelBinder GetBinder(ModelBinderProviderContext context)
    {
        if (context == null)
        {
            throw new ArgumentNullException(nameof(context));
        }

        var modelType = context.Metadata.ModelType;
        var underlyingType = Nullable.GetUnderlyingType(modelType) ?? modelType;

        if (underlyingType == typeof(decimal) || underlyingType == typeof(double) || underlyingType == typeof(float))
        {
            var isNullable = Nullable.GetUnderlyingType(modelType) != null;
            return new InvariantNumberModelBinder(underlyingType, isNullable);
        }

        return null;
    }
}

public class InvariantNumberModelBinder : IModelBinder
{
    private const NumberStyles Style = NumberStyles.Float;

    private readonly Type _underlyingType;
    private readonly bool _isNullable;

    public InvariantNumberModelBinder(Type underlyingType, bool isNullable)
    {
        _underlyingType = underlyingType;
        _isNullable = isNullable;
    }

    public Task BindModelAsync(ModelBindingContext bindingContext)
    {
        if (bindingContext == null)
        {
            throw new ArgumentNullException(nameof(bindingContext));
        }

        var valueProviderResult = bindingContext.ValueProvider.GetValue(bindingContext.ModelName);
        if (valueProviderResult == ValueProviderResult.None)
        {
            return Task.CompletedTask;
        }

        bindingContext.ModelState.SetModelValue(bindingContext.ModelName, valueProviderResult);

        var value = valueProviderResult.FirstValue;

        if (string.IsNullOrWhiteSpace(value))
        {
            if (_isNullable)
            {
                bindingContext.Result = ModelBindingResult.Success(null);
            }

            return Task.CompletedTask;
        }

        if (TryParse(value, CultureInfo.InvariantCulture, out var invariantResult))
        {
            bindingContext.Result = ModelBindingResult.Success(invariantResult);
            return Task.CompletedTask;
        }

        if (TryParse(value, valueProviderResult.Culture, out var cultureResult))
        {
            bindingContext.Result = ModelBindingResult.Success(cultureResult);
            return Task.CompletedTask;
        }

        bindingContext.ModelState.TryAddModelError(
            bindingContext.ModelName,
            $"The value '{value}' is not valid for {bindingContext.ModelMetadata.GetDisplayName()}.");

        return Task.CompletedTask;
    }

    private bool TryParse(string value, CultureInfo culture, out object result)
    {
        if (_underlyingType == typeof(decimal) && decimal.TryParse(value, Style, culture, out var d))
        {
            result = d;
            return true;
        }

        if (_underlyingType == typeof(double) && double.TryParse(value, Style, culture, out var db))
        {
            result = db;
            return true;
        }

        if (_underlyingType == typeof(float) && float.TryParse(value, Style, culture, out var f))
        {
            result = f;
            return true;
        }

        result = null;
        return false;
    }
}
