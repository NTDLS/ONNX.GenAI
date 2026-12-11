namespace LocalAI.Core.Formats
{
    /// <summary>
    /// Finds prompt formats and tool syntaxes by name (as they are stored in configuration).
    /// Model family libraries are added with <see cref="Add(IModelFamily)"/>; the shared ChatML format and Hermes tool
    /// syntax are always present.
    /// </summary>
    public sealed class FormatRegistry
    {
        /// <summary>The tool syntax name that means "the model does not call tools".</summary>
        public const string NoTools = "None";

        private readonly List<IModelFamily> _families = [];
        private readonly Dictionary<string, ChatTemplate> _templates = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, ToolSyntax> _syntaxes = new(StringComparer.OrdinalIgnoreCase);

        public FormatRegistry()
        {
            Add(ChatMLTemplate.Instance);
            Add(HermesToolSyntax.Instance);
        }

        public IReadOnlyList<IModelFamily> Families => _families;
        public IEnumerable<string> ChatTemplateNames => _templates.Keys;
        public IEnumerable<string> ToolSyntaxNames => _syntaxes.Keys;

        public FormatRegistry Add(IModelFamily family)
        {
            _families.Add(family);
            foreach (var template in family.ChatTemplates) Add(template);
            foreach (var syntax in family.ToolSyntaxes) Add(syntax);
            return this;
        }

        public FormatRegistry Add(ChatTemplate template)
        {
            _templates[template.Name] = template;
            return this;
        }

        public FormatRegistry Add(ToolSyntax syntax)
        {
            _syntaxes[syntax.Name] = syntax;
            return this;
        }

        public bool TryGetChatTemplate(string? name, out ChatTemplate template)
        {
            template = null!;
            return name != null && _templates.TryGetValue(name, out template!);
        }

        /// <summary>Finds a tool syntax; "None" (or an empty name) gives null, meaning the model does not call tools.</summary>
        public bool TryGetToolSyntax(string? name, out ToolSyntax? syntax)
        {
            syntax = null;
            if (string.IsNullOrWhiteSpace(name) || name.Equals(NoTools, StringComparison.OrdinalIgnoreCase)) return true;
            if (_syntaxes.TryGetValue(name, out var found))
            {
                syntax = found;
                return true;
            }
            return false;
        }

        public ChatTemplate GetChatTemplate(string name)
            => TryGetChatTemplate(name, out var template) ? template
                : throw new KeyNotFoundException($"No prompt format named '{name}' is registered.");

        public ToolSyntax? GetToolSyntax(string? name)
            => TryGetToolSyntax(name, out var syntax) ? syntax
                : throw new KeyNotFoundException($"No tool syntax named '{name}' is registered.");
    }
}
