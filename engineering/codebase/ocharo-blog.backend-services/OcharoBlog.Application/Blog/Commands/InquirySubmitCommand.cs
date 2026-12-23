using System.Text.Json;
using OcharoBlog.Application.Blog.Models;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoBlog.Application.Blog.Commands;

/// <summary>Represents a command to pass a visitor's enquiry to Marketing.</summary>
public sealed record InquirySubmitCommand : ICommand<AppResult<InquiryReply>>
{
    /// <summary>Gets the enquiry as the public form sent it.</summary>
    public required JsonElement Enquiry { get; init; }
}
