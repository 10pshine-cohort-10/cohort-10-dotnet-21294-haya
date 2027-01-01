using FluentValidation.Results;
using Microsoft.AspNetCore.Mvc;
using TaskManagement.Application.Common;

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

    /// <summary>Maps an expected business failure to its HTTP response (ProblemDetails).</summary>
    public static ActionResult OperationFailed(
        this ControllerBase controller, OperationError error, string conflictTitle = "The request conflicts with existing data.")
    {
        ArgumentNullException.ThrowIfNull(controller);

        switch (error)
        {
            case OperationError.NotFound:
                return controller.Problem(statusCode: StatusCodes.Status404NotFound, title: "Not found.");
            case OperationError.ConcurrencyConflict:
                return controller.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "This item was changed by someone else. Reload it and try again.");
            case OperationError.Conflict:
                return controller.Problem(statusCode: StatusCodes.Status409Conflict, title: conflictTitle);
            case OperationError.InvalidCategory:
                controller.ModelState.AddModelError("categoryId", "Category does not exist.");
                return controller.ValidationProblem(controller.ModelState);
            case OperationError.InvalidAssignee:
                controller.ModelState.AddModelError("assignedToId", "User does not exist.");
                return controller.ValidationProblem(controller.ModelState);
            default:
                return controller.Problem(
                    statusCode: StatusCodes.Status403Forbidden,
                    title: "You are not allowed to do this.");
        }
    }

    private static string ToCamelCase(string name) =>
        string.IsNullOrEmpty(name) ? name : char.ToLowerInvariant(name[0]) + name[1..];
}
