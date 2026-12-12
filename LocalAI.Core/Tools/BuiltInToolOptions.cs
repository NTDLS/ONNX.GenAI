namespace LocalAI.Core.Tools
{
    public sealed class BuiltInToolOptions
    {
        /// <summary>
        /// The default folder relative paths start from, when a call names no workspace (created when missing).
        /// Absolute paths are not limited to it.
        /// </summary>
        public string Root { get; set; } = Path.Combine(Environment.CurrentDirectory, "Workspace");
        /// <summary>The most bytes read_file returns.</summary>
        public int MaxReadBytes { get; set; } = 65536;
        /// <summary>The most entries list_files, find_files and grep return.</summary>
        public int MaxResults { get; set; } = 200;
    }
}
