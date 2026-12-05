using FluentValidation.Results;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace MineOps.Web.Controllers;

public abstract class BaseController : Controller
{
    protected void AddValidationErrors(ValidationResult validationResult)
    {
        foreach (var error in validationResult.Errors)
        {
            var key = error.PropertyName.Contains('.')
                ? error.PropertyName[(error.PropertyName.LastIndexOf('.') + 1)..]
                : error.PropertyName;
            ModelState.AddModelError(key, error.ErrorMessage);
        }
    }

    protected void NotifySuccess(string message) => TempData["Success"] = message;

    protected void NotifyError(string message) => TempData["Error"] = message;

    protected FileResult CsvFile(byte[] content, string fileName) =>
        File(content, "text/csv; charset=utf-8", fileName);

    protected static string CsvFileName(string prefix) =>
        $"{prefix}_{DateTime.UtcNow:yyyyMMdd_HHmm}.csv";

    protected static IEnumerable<SelectListItem> EnumSelectList<TEnum>() where TEnum : struct, Enum =>
        Enum.GetValues<TEnum>().Select(value => new SelectListItem
        {
            Value = value.ToString(),
            Text = DisplayEnum(value)
        });

    public static string DisplayEnum<TEnum>(TEnum value) where TEnum : struct, Enum =>
        SplitCamelCase(value.ToString());

    public static string DisplayEnum(object? value) =>
        value is null ? string.Empty : SplitCamelCase(value.ToString() ?? string.Empty);

    private static string SplitCamelCase(string value) =>
        string.Concat(value.Select((character, index) =>
            index > 0 && char.IsUpper(character) && (index + 1 >= value.Length || !char.IsUpper(value[index - 1]) || (index + 1 < value.Length && char.IsLower(value[index + 1])))
                ? " " + character
                : character.ToString()));
}
