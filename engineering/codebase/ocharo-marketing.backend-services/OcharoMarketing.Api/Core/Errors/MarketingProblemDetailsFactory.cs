using OcharoMarketing.Application.Core.Errors;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using WoD.Sdk.Beta.Be.Web.ErrorMapping;
using WoD.Sdk.Beta.Be.Web.ExceptionHandling.Factories;

namespace OcharoMarketing.Api.Core.Errors;

/// <summary>Builds an application failure as the be sdk does, then adds its own title and reason.</summary>
public sealed class MarketingProblemDetailsFactory(
    IErrorHttpStatusCodeMapper statusMapper,
    IErrorMessageMapper messageMapper,
    IFieldErrorMessageMapper fieldMessageMapper) : IAppErrorProblemDetailsFactory
{
    /// <summary>The details of an error a client acts on, each under its own name.</summary>
    private static readonly string[] Named = [MarketingErrors.ReasonKey, MarketingErrors.ScheduledAtKey];

    private readonly AppErrorProblemDetailsFactory factory = new(statusMapper, messageMapper, fieldMessageMapper);

    /// <inheritdoc />
    public Microsoft.AspNetCore.Mvc.ProblemDetails Create(AppError error, HttpContext httpContext)
    {
        var problem = factory.Create(error, httpContext);
        if (error.Metadata?.TryGetValue(MarketingErrors.TitleKey, out var title) == true && title is string text)
            problem.Title = text;
        foreach (var key in Named)
            if (error.Metadata?.GetValueOrDefault(key) is { } value) problem.Extensions[key] = value;
        return problem;
    }
}
