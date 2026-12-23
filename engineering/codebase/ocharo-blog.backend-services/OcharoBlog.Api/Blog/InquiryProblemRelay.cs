using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using OcharoBlog.Application.Blog.Models;

namespace OcharoBlog.Api.Blog;

/// <summary>Retains the public failure contract at the Marketing enquiry relay boundary.</summary>
internal static class InquiryProblemRelay
{
    internal static ProblemDetails Read(InquiryReply upstream, HttpContext context)
    {
        var status = upstream.StatusCode;
        if (status is < 400 or > 599) status = 503;
        var problem = new ProblemDetails
        {
            Status = status, Type = "about:blank", Title = ReasonPhrases.GetReasonPhrase(status),
            Detail = DefaultDetail(status),
            Instance = context.Request.Path.HasValue ? context.Request.Path.Value : "/api/public/inquiries",
        };
        CopyHeaders(upstream, context.Response);
        if (upstream.MediaType is not ("application/problem+json" or "application/json") || upstream.Body is null)
            return problem;
        try
        {
            using var document = JsonDocument.Parse(upstream.Body);
            var body = document.RootElement;
            if (body.ValueKind != JsonValueKind.Object || !body.TryGetProperty("status", out var declared)
                || declared.ValueKind != JsonValueKind.Number
                    || !declared.TryGetInt32(out var declaredStatus)
                    || declaredStatus != status
                || Text(body, "type", 512) is not { } type || !Uri.TryCreate(type, UriKind.RelativeOrAbsolute, out _)
                || Text(body, "title", 200) is not { } title) return problem;
            if (status < 500)
            {
                problem.Type = type;
                problem.Title = title;
                problem.Detail = Text(body, "detail", 2000) ?? problem.Detail;
                if (Errors(body) is { Count: > 0 } errors)
                {
                    problem = new ValidationProblemDetails(errors)
                    {
                        Status = status, Type = problem.Type, Title = problem.Title,
                        Detail = problem.Detail, Instance = problem.Instance,
                    };
                }
            }
            foreach (var key in new[] { "traceId", "requestId" })
                if (Text(body, key, 256) is { } id)
                    problem.Extensions[key == "traceId" ? "upstreamTraceId" : "upstreamRequestId"] = id;
            if (Text(body, "code", 128) is { } code && code.All(c => char.IsLetterOrDigit(c) || c is '_' or '-' or '.')
                && (status < 500 || code is "Unexpected" or "Unavailable" or "Timeout" or "ServiceUnavailable"))
                problem.Extensions["code"] = code;
            return problem;
        }
        catch (JsonException) { return problem; }
    }

    /// <summary>Returns what the visitor can do about a refusal that states no reason of its own.</summary>
    private static string DefaultDetail(int status) => status switch
    {
        >= 500 => "We could not confirm delivery. Your enquiry may already be saved. Keep your details unchanged "
            + "and retry to recover the same reference.",
        StatusCodes.Status429TooManyRequests =>
            "Too many enquiries are arriving. Your details are fine: wait a minute, then send again.",
        StatusCodes.Status413PayloadTooLarge => "The enquiry is too long. Shorten the message, then send again.",
        _ => "The enquiry could not be accepted. Review the supplied details and try again.",
    };

    private static string? Text(JsonElement body, string key, int maximum)
    {
        if (!body.TryGetProperty(key, out var value) || value.ValueKind != JsonValueKind.String) return null;
        var text = value.GetString();
        return !string.IsNullOrWhiteSpace(text) && text.Length <= maximum && !text.Any(char.IsControl) ? text : null;
    }

    private static Dictionary<string, string[]>? Errors(JsonElement body)
    {
        if (!body.TryGetProperty("errors", out var fields) || fields.ValueKind != JsonValueKind.Object) return null;
        var errors = new Dictionary<string, string[]>();
        foreach (var field in fields.EnumerateObject())
        {
            if (errors.Count >= 50 || field.Name.Length > 128 || field.Name.Any(char.IsControl)
                || field.Value.ValueKind != JsonValueKind.Array) return null;
            var values = field.Value.EnumerateArray().Take(11).ToArray();
            if (values.Length > 10
                || values.Any(v =>
                    v.ValueKind != JsonValueKind.String
                        || v.GetString() is not { Length: <= 1000 } message
                        || message.Any(char.IsControl)))
                return null;
            errors[field.Name] = values.Select(v => v.GetString()!).ToArray();
        }
        return errors;
    }

    private static void CopyHeaders(InquiryReply upstream, HttpResponse response)
    {
        if (upstream.RetryAfter is { } retry && RetryConditionHeaderValue.TryParse(retry, out var after))
            response.Headers.RetryAfter = after.ToString();
        foreach (var challenge in upstream.Challenges.Take(8))
            if (challenge.Length <= 2048 && !challenge.Any(char.IsControl)
                && AuthenticationHeaderValue.TryParse(challenge, out var parsed))
                response.Headers.Append("WWW-Authenticate", parsed.ToString());
        var methods = upstream.AllowedMethods.SelectMany(value => value.Split(',')).Select(value => value.Trim())
            .Take(32)
            .Where(value =>
                value.Length is > 0 and <= 32 && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'));
        var allow = string.Join(", ", methods);
        if (allow.Length > 0) response.Headers.Allow = allow;
    }
}
