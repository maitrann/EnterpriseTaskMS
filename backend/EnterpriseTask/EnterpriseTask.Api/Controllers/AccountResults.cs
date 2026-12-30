using EnterpriseTask.Application.Users;
using Microsoft.AspNetCore.Mvc;

namespace EnterpriseTask.Api.Controllers;

internal static class AccountResults
{
    /// <summary>The screen words the message from the reason in "type".</summary>
    public static IActionResult Answer(this ControllerBase controller, AccountOutcome outcome) => outcome switch
    {
        AccountOutcome.Saved => controller.NoContent(),
        AccountOutcome.NotFound => controller.NotFound(),
        AccountOutcome.Unavailable => controller.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Account service unavailable", type: "account:Unavailable"),
        _ => controller.Problem(statusCode: StatusCodes.Status409Conflict, title: "Account not changed", type: $"account:{outcome}")
    };
}
