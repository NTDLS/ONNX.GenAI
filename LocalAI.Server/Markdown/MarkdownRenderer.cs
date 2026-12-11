using Markdig;
using Markdig.Renderers;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace LocalAI.Server.Markdown
{
    /// <summary>
    /// Renders chat messages as HTML for the chat page: CommonMark plus the advanced extensions (tables, task lists,
    /// footnotes, auto links, ...), emoji shortcodes and smileys (:rocket:, :-)), and single line breaks kept as written.
    /// Model output is not trusted: raw HTML is escaped and links that are not http, https or mailto are removed.
    /// </summary>
    public sealed class MarkdownRenderer
    {
        private static readonly string[] SafeSchemes = ["http", "https", "mailto"];

        private readonly MarkdownPipeline _pipeline = new MarkdownPipelineBuilder()
            .UseAdvancedExtensions()
            .UseEmojiAndSmiley()
            .UseSoftlineBreakAsHardlineBreak()
            .DisableHtml()
            .Build();

        public string ToHtml(string? markdown)
        {
            if (string.IsNullOrEmpty(markdown)) return string.Empty;

            var document = Markdig.Markdown.Parse(markdown, _pipeline);
            foreach (var link in document.Descendants<LinkInline>())
            {
                if (!IsSafe(link.Url)) link.Url = string.Empty;
            }
            foreach (var link in document.Descendants<AutolinkInline>())
            {
                if (!link.IsEmail && !IsSafe(link.Url)) link.Url = string.Empty;
            }

            using var writer = new StringWriter();
            var renderer = new HtmlRenderer(writer);
            _pipeline.Setup(renderer);
            renderer.Render(document);
            writer.Flush();
            return writer.ToString();
        }

        /// <summary>Relative links, anchors and http(s)/mailto links; never javascript:, data: and the like.</summary>
        private static bool IsSafe(string? url)
        {
            if (string.IsNullOrWhiteSpace(url)) return true;
            var trimmed = url.Trim();
            int colon = trimmed.IndexOf(':');
            if (colon < 0) return true;
            //A colon after the first slash, ? or # is part of a relative path, not a scheme.
            int boundary = trimmed.IndexOfAny(['/', '?', '#']);
            if (boundary >= 0 && boundary < colon) return true;
            var scheme = trimmed[..colon];
            return SafeSchemes.Contains(scheme, StringComparer.OrdinalIgnoreCase);
        }
    }
}
