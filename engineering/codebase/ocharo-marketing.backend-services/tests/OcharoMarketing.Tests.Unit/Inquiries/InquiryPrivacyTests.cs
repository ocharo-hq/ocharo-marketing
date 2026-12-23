using System.Reflection;
using System.Runtime.CompilerServices;
using AwesomeAssertions;
using OcharoMarketing.Api.Inquiries.Controllers;
using OcharoMarketing.Application.Inquiries.Models;
using OcharoMarketing.Domain.Inquiries.Entities;
using OcharoMarketing.Infrastructure.Inquiries.Services;
using Xunit;

namespace OcharoMarketing.Tests.Unit.Inquiries;

/// <summary>Printing an enquiry's data shows none of it, so no log of an argument, a request or a row can.</summary>
public sealed class InquiryPrivacyTests
{
    private const string Private = "zz-private";

    private static readonly string[] PrivateNames =
        ["Name", "Contact", "Message", "Note", "AssignedTo", "NextStep", "Search", "SearchText"];

    [Fact]
    public void Print_ShouldShowNoPrivateText_ForEveryTypeThatHoldsSome()
    {
        Type[] markers =
            [typeof(InquiriesController), typeof(InquiryInput), typeof(InquiryService), typeof(InquiryEntity)];
        var types = markers.Select(marker => marker.Assembly)
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type.Namespace?.Contains(".Inquiries", StringComparison.Ordinal) == true)
            .Where(type => type is { IsClass: true, IsAbstract: false } && PrivateProperties(type).Any())
            .ToArray();

        types.Should().HaveCountGreaterThanOrEqualTo(9);
        foreach (var type in types)
        {
            var value = RuntimeHelpers.GetUninitializedObject(type);
            foreach (var property in PrivateProperties(type)) property.SetValue(value, Private);

            value.ToString().Should().NotContain(Private, type.Name);
        }
    }

    private static IEnumerable<PropertyInfo> PrivateProperties(Type type) =>
        type.GetProperties().Where(property =>
            property.PropertyType == typeof(string) && property.CanWrite && PrivateNames.Contains(property.Name));
}
