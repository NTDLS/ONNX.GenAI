using LocalAI.Core.Chat;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LocalAI.Core.Tools
{
    /// <summary>
    /// File tools that run on the server: read_file, write_file, list_files, find_files and grep.
    /// Relative paths start from the workspace folder; absolute paths can point anywhere on the machine.
    /// </summary>
    /// <param name="options">Read before each use, so settings can change while the tools are in use.</param>
    public sealed class BuiltInTools(Func<BuiltInToolOptions> options, ILogger<BuiltInTools>? logger = null)
    {
        private readonly ILogger _logger = logger ?? NullLogger<BuiltInTools>.Instance;

        public BuiltInTools(BuiltInToolOptions options, ILogger<BuiltInTools>? logger = null)
            : this(() => options, logger)
        {
        }

        private static readonly EnumerationOptions Recursive = new()
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System
        };

        private static readonly EnumerationOptions TopLevel = new()
        {
            RecurseSubdirectories = false,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System
        };

        public IReadOnlyList<ToolDefinition> Definitions { get; } =
        [
            Define("read_file", "Read a text file. Returns the file's lines, numbered from 1.",
                """
                {"type":"object","properties":{
                  "path":{"type":"string","description":"Path of the file: relative to the workspace root, or absolute."},
                  "start_line":{"type":"integer","description":"First line to return (1-based). Optional."},
                  "max_lines":{"type":"integer","description":"Most lines to return. Optional."}
                },"required":["path"]}
                """),
            Define("write_file", "Create or overwrite a text file (folders are created as needed).",
                """
                {"type":"object","properties":{
                  "path":{"type":"string","description":"Path of the file: relative to the workspace root, or absolute."},
                  "content":{"type":"string","description":"The full text to write."},
                  "append":{"type":"boolean","description":"Append to the file instead of replacing it. Optional."}
                },"required":["path","content"]}
                """),
            Define("list_files", "List the files and folders in a folder.",
                """
                {"type":"object","properties":{
                  "path":{"type":"string","description":"Folder: relative to the workspace root, or absolute. Defaults to the root."},
                  "recursive":{"type":"boolean","description":"Include sub folders. Optional."}
                }}
                """),
            Define("find_files", "Find files whose names match a wildcard pattern such as *.cs or report*.txt.",
                """
                {"type":"object","properties":{
                  "pattern":{"type":"string","description":"Wildcard pattern for the file name (* and ?)."},
                  "path":{"type":"string","description":"Folder to search: relative to the workspace root, or absolute. Defaults to the root."}
                },"required":["pattern"]}
                """),
            Define("grep", "Search the contents of text files for a regular expression. Returns file:line: text for each match.",
                """
                {"type":"object","properties":{
                  "pattern":{"type":"string","description":"The regular expression (or plain text) to search for."},
                  "path":{"type":"string","description":"File or folder to search: relative to the workspace root, or absolute. Defaults to the root."},
                  "file_pattern":{"type":"string","description":"Only search files whose names match this wildcard, e.g. *.md. Optional."},
                  "ignore_case":{"type":"boolean","description":"Match without regard to case. Optional."}
                },"required":["pattern"]}
                """)
        ];

        private static ToolDefinition Define(string name, string description, string parameters) => new()
        {
            Type = "function",
            Function = new FunctionDefinition
            {
                Name = name,
                Description = description,
                Parameters = JsonDocument.Parse(parameters).RootElement.Clone()
            }
        };

        /// <summary>
        /// The default workspace folder, used when a call does not name one (created when missing).
        /// </summary>
        public string Root => WorkspaceFor(null);

        /// <summary>The workspace folder for a call: the given one, or the default (created when missing).</summary>
        private string WorkspaceFor(string? workspace)
        {
            var root = Path.GetFullPath(string.IsNullOrWhiteSpace(workspace) ? options().Root : workspace.Trim());
            Directory.CreateDirectory(root);
            return root;
        }

        /// <summary>
        /// Runs a tool. Errors (bad arguments, missing files) are returned as text
        /// for the model to read rather than thrown.
        /// </summary>
        /// <param name="workspace">The folder relative paths start from (e.g. one per chat); empty uses <see cref="Root"/>.</param>
        public ToolExecutionResult Execute(string name, string? arguments, string? workspace = null)
        {
            try
            {
                var root = WorkspaceFor(workspace);
                using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(arguments) ? "{}" : arguments);
                var args = document.RootElement;
                if (args.ValueKind != JsonValueKind.Object) throw new ToolException("The arguments must be a JSON object.");

                var content = name switch
                {
                    "read_file" => ReadFile(args, root),
                    "write_file" => WriteFile(args, root),
                    "list_files" => ListFiles(args, root),
                    "find_files" => FindFiles(args, root),
                    "grep" => Grep(args, root),
                    _ => throw new ToolException($"There is no tool named '{name}'.")
                };
                return new ToolExecutionResult(name, content, false);
            }
            catch (Exception ex) when (ex is ToolException or JsonException or IOException or UnauthorizedAccessException or ArgumentException or RegexMatchTimeoutException)
            {
                _logger.LogInformation("Tool {Tool} failed: {Message}", name, ex.Message);
                return new ToolExecutionResult(name, $"Error: {ex.Message}", true);
            }
        }

        #region Tools.

        private string ReadFile(JsonElement args, string root)
        {
            var path = Resolve(root, RequiredString(args, "path"));
            if (!File.Exists(path)) throw new ToolException($"The file '{Relative(root, path)}' does not exist.");

            int start = Math.Max(1, OptionalInt(args, "start_line") ?? 1);
            int? maxLines = OptionalInt(args, "max_lines");
            int maxBytes = Math.Max(1024, options().MaxReadBytes);

            var output = new StringBuilder();
            int number = 0, written = 0;
            bool truncated = false;
            foreach (var line in File.ReadLines(path))
            {
                number++;
                if (number < start) continue;
                if (maxLines.HasValue && written >= maxLines.Value) { truncated = true; break; }
                var text = $"{number}: {line}\n";
                if (output.Length + text.Length > maxBytes) { truncated = true; break; }
                output.Append(text);
                written++;
            }

            if (number == 0) return $"{Relative(root, path)} is empty.";
            if (written == 0) return $"{Relative(root, path)} has only {number} lines.";
            if (truncated) output.Append($"[... more lines follow; read again with start_line={start + written} ...]\n");
            return output.ToString();
        }

        private string WriteFile(JsonElement args, string root)
        {
            var path = Resolve(root, RequiredString(args, "path"));
            var content = args.TryGetProperty("content", out var c) && c.ValueKind == JsonValueKind.String
                ? c.GetString()!
                : throw new ToolException("'content' is required and must be a string.");
            bool append = args.TryGetProperty("append", out var a) && a.ValueKind == JsonValueKind.True;

            if (Directory.Exists(path)) throw new ToolException($"'{Relative(root, path)}' is a folder.");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            bool existed = File.Exists(path);
            if (append) File.AppendAllText(path, content);
            else File.WriteAllText(path, content);

            var verb = append ? "Appended" : existed ? "Overwrote" : "Created";
            return $"{verb} {Relative(root, path)} ({Encoding.UTF8.GetByteCount(content)} bytes).";
        }

        private string ListFiles(JsonElement args, string root)
        {
            var path = Resolve(root, OptionalString(args, "path") ?? ".");
            if (!Directory.Exists(path)) throw new ToolException($"The folder '{Relative(root, path)}' does not exist.");
            bool recursive = args.TryGetProperty("recursive", out var r) && r.ValueKind == JsonValueKind.True;
            int max = MaxResults();

            var output = new StringBuilder();
            int count = 0;
            var options = recursive ? Recursive : TopLevel;
            foreach (var directory in Directory.EnumerateDirectories(path, "*", options).Order(StringComparer.OrdinalIgnoreCase))
            {
                if (count++ >= max) break;
                output.Append(Relative(root, directory).Replace('\\', '/')).Append("/\n");
            }
            foreach (var file in Directory.EnumerateFiles(path, "*", options).Order(StringComparer.OrdinalIgnoreCase))
            {
                if (count++ >= max) break;
                output.Append(Relative(root, file).Replace('\\', '/')).Append($" ({new FileInfo(file).Length} bytes)\n");
            }

            if (count == 0) return $"{Relative(root, path)} is empty.";
            if (count > max) output.Append($"[... stopped after {max} entries ...]\n");
            return output.ToString();
        }

        private string FindFiles(JsonElement args, string root)
        {
            var pattern = RequiredString(args, "pattern");
            //Accept "**/*.md" style patterns: only the file name part matters, the search is always recursive.
            pattern = pattern.Replace('\\', '/');
            if (pattern.Contains('/')) pattern = pattern[(pattern.LastIndexOf('/') + 1)..];
            if (pattern.Length == 0) pattern = "*";

            var path = Resolve(root, OptionalString(args, "path") ?? ".");
            if (!Directory.Exists(path)) throw new ToolException($"The folder '{Relative(root, path)}' does not exist.");
            int max = MaxResults();

            var matches = Directory.EnumerateFiles(path, pattern, Recursive)
                .Select(o => Relative(root, o).Replace('\\', '/'))
                .Order(StringComparer.OrdinalIgnoreCase)
                .Take(max + 1)
                .ToList();

            if (matches.Count == 0) return $"No files match '{pattern}'.";
            var output = string.Join("\n", matches.Take(max));
            return matches.Count > max ? output + $"\n[... stopped after {max} files ...]" : output;
        }

        private string Grep(JsonElement args, string root)
        {
            var pattern = RequiredString(args, "pattern");
            bool ignoreCase = args.TryGetProperty("ignore_case", out var i) && i.ValueKind == JsonValueKind.True;
            var filePattern = OptionalString(args, "file_pattern") ?? "*";
            var path = Resolve(root, OptionalString(args, "path") ?? ".");
            int max = MaxResults();

            Regex regex;
            var options = RegexOptions.CultureInvariant | (ignoreCase ? RegexOptions.IgnoreCase : RegexOptions.None);
            try
            {
                regex = new Regex(pattern, options, TimeSpan.FromSeconds(1));
            }
            catch (ArgumentException)
            {
                regex = new Regex(Regex.Escape(pattern), options, TimeSpan.FromSeconds(1)); //Not a valid regex: search for the text.
            }

            IEnumerable<string> files = File.Exists(path) ? [path]
                : Directory.Exists(path) ? Directory.EnumerateFiles(path, filePattern, Recursive).Order(StringComparer.OrdinalIgnoreCase)
                : throw new ToolException($"'{Relative(root, path)}' does not exist.");

            var output = new StringBuilder();
            int matches = 0;
            foreach (var file in files)
            {
                if (IsProbablyBinary(file)) continue;
                int number = 0;
                foreach (var line in File.ReadLines(file))
                {
                    number++;
                    if (!regex.IsMatch(line)) continue;
                    if (matches++ >= max)
                    {
                        output.Append($"[... stopped after {max} matches ...]\n");
                        return output.ToString();
                    }
                    var text = line.Length > 300 ? line[..300] + "..." : line;
                    output.Append($"{Relative(root, file).Replace('\\', '/')}:{number}: {text}\n");
                }
            }

            return matches == 0 ? $"No matches for '{pattern}'." : output.ToString();
        }

        #endregion

        #region Helpers.

        /// <summary>
        /// Resolves a path: relative paths start from the workspace folder, absolute paths are used as they are.
        /// </summary>
        private static string Resolve(string root, string path)
        {
            var trimmed = path.Trim().Replace('/', Path.DirectorySeparatorChar);
            return Path.GetFullPath(Path.IsPathRooted(trimmed) ? trimmed : Path.Combine(root, trimmed));
        }

        private static bool IsInside(string root, string path)
        {
            var rootWithSeparator = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
            return path.Equals(root, StringComparison.OrdinalIgnoreCase)
                || path.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>A path as it is shown to the model: relative inside the workspace, absolute outside it.</summary>
        private static string Relative(string root, string path)
        {
            if (!IsInside(root, path)) return path;
            var relative = Path.GetRelativePath(root, path);
            return relative == "." ? "(workspace root)" : relative;
        }

        private int MaxResults() => Math.Max(1, options().MaxResults);

        private static bool IsProbablyBinary(string file)
        {
            try
            {
                using var stream = File.OpenRead(file);
                var buffer = new byte[Math.Min(4096, (int)Math.Min(int.MaxValue, stream.Length))];
                int read = stream.Read(buffer, 0, buffer.Length);
                return Array.IndexOf(buffer, (byte)0, 0, read) >= 0;
            }
            catch (IOException)
            {
                return true;
            }
        }

        private static string RequiredString(JsonElement args, string name)
            => OptionalString(args, name) is string value && value.Length > 0
                ? value
                : throw new ToolException($"'{name}' is required.");

        private static string? OptionalString(JsonElement args, string name)
            => args.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

        private static int? OptionalInt(JsonElement args, string name)
        {
            if (!args.TryGetProperty(name, out var value)) return null;
            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)) return number;
            if (value.ValueKind == JsonValueKind.String && int.TryParse(value.GetString(), out number)) return number;
            return null;
        }

        #endregion
    }
}
