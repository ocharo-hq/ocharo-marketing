namespace OcharoBlog.Application.Blog.Site;

/// <summary>Renders the browser's marks of a public app: its icon and the colour of the browser's own frame.</summary>
internal static class SiteIcon
{
    /// <summary>Renders the elements the page's head carries.</summary>
    /// <param name="paper">The page's background as six hexadecimal digits.</param>
    /// <param name="accent">The icon's background as six hexadecimal digits.</param>
    public static string Render(string paper, string accent)
    {
        return $"<meta name=\"theme-color\" content=\"#{paper}\"><link rel=\"icon\" type=\"image/svg+xml\" "
            + "href=\"data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 32 32'%3E%3Crect "
            + $"width='32' height='32' rx='7' fill='%23{accent}'/%3E%3Ctext x='16' y='24' font-family='Georgia' "
            + "font-size='27' text-anchor='middle' fill='white'%3EO%3C/text%3E%3C/svg%3E\">";
    }
}
