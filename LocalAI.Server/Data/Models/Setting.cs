namespace LocalAI.Server.Data.Models
{
    /// <summary>
    /// A server-wide setting.
    /// </summary>
    public sealed class Setting
    {
        public string Name { get; set; } = string.Empty;
        public string Value { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
    }
}
