using ClassDesk.Application.Common.Models;
using ClassDesk.Application.Common.Validation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace ClassDesk.Api.Middleware;

/// <summary>
/// The standard error body for requests that can't be accepted, with every reason in plain words —
/// so people can fix the problem themselves instead of seeing "Request failed".
/// </summary>
public static class InvalidRequestResponses
{
    public const string NoReason = "Some details are missing or not valid. Please check and try again.";
    private const string Unreadable = "The details sent could not be read. Refresh the page and try again.";

    /// <summary>All the reasons in one message, for apps that only show the top-level message.</summary>
    public static string Summary(IEnumerable<ApiError> errors)
    {
        var messages = errors.Select(e => e.Message.Trim()).Where(m => m.Length > 0).Distinct().ToList();
        return messages.Count == 0 ? NoReason : string.Join(" ", messages);
    }

    /// <summary>
    /// For requests the framework rejects before our validators run: a value in the wrong format
    /// (for example an empty time or date box), a missing required field, or a body that isn't valid JSON.
    /// </summary>
    public static IActionResult FromModelState(ActionContext context)
    {
        var bodyParameters = context.ActionDescriptor.Parameters
            .Where(p => p.BindingInfo?.BindingSource == BindingSource.Body)
            .Select(p => p.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var errors = new List<ApiError>();
        var unreadable = false;
        foreach (var (key, entry) in context.ModelState)
        {
            if (entry.Errors.Count == 0) continue;

            // "$" / "" / the body parameter itself: the body as a whole couldn't be read.
            if (key is "" or "$" || bodyParameters.Contains(key))
            {
                unreadable = true;
                continue;
            }

            // "$.startTime" comes from reading the JSON; a plain "Reason" from a required field left out.
            var fromJson = key.StartsWith("$.", StringComparison.Ordinal);
            var path = fromJson ? key[2..] : key;
            foreach (var parameter in bodyParameters)
            {
                if (path.StartsWith(parameter + ".", StringComparison.OrdinalIgnoreCase))
                    path = path[(parameter.Length + 1)..];
            }

            var name = FriendlyValidation.DisplayName(LastSegment(path));
            var missing = !fromJson && entry.Errors.Any(e => e.ErrorMessage.Contains("required", StringComparison.OrdinalIgnoreCase));
            errors.Add(new ApiError("VALIDATION_ERROR", missing ? $"{name} is required." : $"{name} is missing or not valid.", path));
        }

        if (errors.Count == 0 && unreadable)
            errors.Add(new ApiError("VALIDATION_ERROR", Unreadable));

        var correlationId = context.HttpContext.Items["CorrelationId"]?.ToString();
        return new BadRequestObjectResult(ApiResponse<object>.Fail(Summary(errors), errors, correlationId));
    }

    /// <summary>"records[0].status" → "status".</summary>
    private static string LastSegment(string path)
    {
        var last = path.Split('.')[^1];
        var bracket = last.IndexOf('[');
        return bracket >= 0 ? last[..bracket] : last;
    }
}
