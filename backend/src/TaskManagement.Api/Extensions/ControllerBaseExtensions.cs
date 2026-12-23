using FluentValidation.Results;
using Microsoft.AspNetCore.Mvc;

namespace TaskManagement.Api.Extensions;

public static class ControllerBaseExtensions
{
    /// <summary>Turns FluentValidation errors into a 400 ValidationProblemDetails with camelCase field names.</summary>
    public static ActionResult ValidationFailed(this ControllerBase controller, ValidationResult validation)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(validation);

        // ModelState keys ignore case: entries created by model binding (e.g. "Search" from the query string)
        // would keep their PascalCase key. Binding errors never get here ([ApiController] returns 400 first).
        controller.ModelState.Clear();
        foreach (var error in validation.Errors)
        {
            controller.ModelState.AddModelError(ToCamelCase(error.PropertyName), error.ErrorMessage);
        }

        return controller.ValidationProblem(controller.ModelState);
    }

    private static string ToCamelCase(string name) =>
        string.IsNullOrEmpty(name) ? name : char.ToLowerInvariant(name[0]) + name[1..];
}
