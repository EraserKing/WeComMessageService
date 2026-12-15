using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Todo.Models;

namespace Todo.Filters
{
    /// <summary>Turns a validation failure into a 400 with a readable message instead of a 500.</summary>
    public sealed class TodoValidationExceptionFilter : IExceptionFilter
    {
        public void OnException(ExceptionContext context)
        {
            if (context.Exception is not TodoValidationException exception)
            {
                return;
            }

            context.Result = new BadRequestObjectResult(new ApiError(exception.Message));
            context.ExceptionHandled = true;
        }
    }
}
