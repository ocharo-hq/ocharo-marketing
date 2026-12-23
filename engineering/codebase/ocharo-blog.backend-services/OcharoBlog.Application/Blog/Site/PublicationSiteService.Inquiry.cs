using OcharoBlog.Application.Blog.Models;

namespace OcharoBlog.Application.Blog.Site;

public sealed partial class PublicationSiteService
{
    /// <summary>Holds the address the enquiry form posts to, with script or without.</summary>
    private const string InquiryAction = "/api/public/inquiries";

    private static readonly IReadOnlyList<(string Value, string Label)> ContactMethods =
        [("telegram", "Telegram"), ("email", "Email"), ("phone", "Phone")];

    /// <summary>Renders the page a visitor sees after sending an enquiry without script.</summary>
    /// <param name="outcome">What became of the enquiry.</param>
    /// <param name="ct">The cancellation token.</param>
    public async Task<SitePage> RenderInquiryAsync(InquiryOutcome outcome, CancellationToken ct)
    {
        return Html(InquiryPage(await BuildBareModelAsync("en", ct), outcome), false);
    }

    private static string InquiryPage(Model m, InquiryOutcome outcome)
    {
        var isSaved = outcome.Reference is not null;
        var heading = isSaved ? "Your enquiry is saved" : "Your enquiry was not sent";
        var advice = isSaved
            ? $"Reference {outcome.Reference}. No order or payment was placed. Ocharo will answer you directly."
            : outcome.Problem ?? "Something went wrong on our side. Please try again in a minute.";
        var form = outcome.Form is { } filled ? Form(filled) : "";
        var html = Start(m, "catalogue", heading, advice, "/catalogue/", isIndexable: false)
            + $"<main id=\"main\" class=\"section narrow\"><p class=\"eyebrow\">Ocharo Catalogue</p><h1>{heading}."
            + $"</h1><p class=\"deck\" role=\"{(isSaved ? "status" : "alert")}\">{E(advice)}</p>{form}"
            + "<p><a class=\"button\" href=\"/catalogue/\">Back to the catalogue →</a></p></main>"
            + End(m, "catalogue");
        return LocalizeCatalogueLinks(html, m.Locale);
    }

    /// <summary>Renders how a piece is asked about: the form, or the way to it from a static copy.</summary>
    private static string Enquiry(Model m, CatalogueProduct p)
    {
        if (!m.IsStaticExport)
        {
            return Form(new InquiryForm
            {
                SubmissionId = Guid.NewGuid().ToString(),
                ProductId = p.Id,
                // Marketing refuses an enquiry from a preview, so an editor's trial reaches nobody.
                SourcePath = (m.Preview ? "/preview/apps" : "") + ProductPath(p),
                Message = $"I would like to ask about {p.Name}.",
            });
        }

        // A static host answers no enquiry, so its visitors go to the live site's own form.
        if (m.Settings.BaseUrl is not { } origin) return "";

        var form = origin + CatalogueLocaleUrl(ProductPath(p), m.Locale) + "#enquiry";
        return $"<p><a class=\"button\" data-live-enquiry href=\"{E(form)}\">Send an enquiry →</a></p>";
    }

    /// <summary>Renders the enquiry form with what the visitor already filled in.</summary>
    private static string Form(InquiryForm filled)
    {
        var methods = Join(ContactMethods.Select(method =>
            $"<option value=\"{method.Value}\"{(method.Value == filled.ContactMethod ? " selected" : "")}>"
                + $"{method.Label}</option>"));
        return $"<form class=\"enquiry-form\" method=\"post\" action=\"{InquiryAction}\" data-inquiry>"
            + Hidden("submissionId", filled.SubmissionId)
            + Hidden("productId", filled.ProductId)
            + Hidden("sourcePath", filled.SourcePath)
            + $"<label>Your name<input name=\"name\" value=\"{E(filled.Name)}\" required maxlength=\"100\" "
            + $"autocomplete=\"name\"></label><label>Contact method<select name=\"contactMethod\">{methods}</select>"
            + $"</label><label>Contact<input name=\"contact\" value=\"{E(filled.Contact)}\" required maxlength=\"180\" "
            + $"autocomplete=\"off\"></label><label>Your message<textarea name=\"message\" required "
            + $"maxlength=\"3000\">{E(filled.Message)}</textarea></label><label class=\"consent\"><input "
            + $"type=\"checkbox\" name=\"consent\" value=\"true\" required> I consent to Ocharo contacting me about "
            + $"this enquiry.</label><input type=\"text\" name=\"website\" tabindex=\"-1\" autocomplete=\"off\" "
            + $"class=\"honeypot\" aria-hidden=\"true\"><button class=\"button\" type=\"submit\">Send enquiry</button>"
            + $"<p role=\"status\" data-inquiry-status></p></form>";
    }

    private static string Hidden(string name, string? value)
    {
        return $"<input type=\"hidden\" name=\"{name}\" value=\"{E(value)}\">";
    }
}
