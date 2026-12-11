using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LocalAI.Core.Inference
{
    /// <summary>
    /// Finds the folder to load a model from. Models published for ONNX Runtime GenAI already have a genai_config.json.
    /// Models exported for transformers.js (onnx\model*.onnx) do not, so one is generated from the Hugging Face
    /// config.json in a prepared folder that hard links the model files (the download folder is never changed).
    /// </summary>
    /// <param name="preparedRoot">Where generated configs are written (one sub folder per model).</param>
    public sealed partial class ModelLocator(string preparedRoot, ILogger<ModelLocator>? logger = null)
    {
        private readonly ILogger _logger = logger ?? NullLogger<ModelLocator>.Instance;

        private const string GenAiConfig = "genai_config.json";

        /// <summary>The order in which transformers.js variants are preferred on the CPU.</summary>
        private static readonly string[] PreferredOnnxFiles =
            ["model_q4.onnx", "model_int8.onnx", "model_quantized.onnx", "model_uint8.onnx", "model.onnx"];

        private static readonly string[] TokenizerFiles =
            ["tokenizer.json", "tokenizer_config.json", "special_tokens_map.json", "added_tokens.json",
             "vocab.json", "merges.txt", "generation_config.json", "config.json"];

        /// <summary>
        /// Returns why the model cannot be used, or null when it looks complete.
        /// </summary>
        public string? CheckAvailability(ModelDefinition definition) => CheckAvailability(definition.Path, definition.Variant);

        /// <summary>
        /// Returns why the model in <paramref name="path"/> cannot be used, or null when it looks complete.
        /// </summary>
        public string? CheckAvailability(string path, string? variant)
        {
            if (!Directory.Exists(path))
            {
                return $"The model folder does not exist: {path}";
            }

            try
            {
                var (directory, onnxFile) = FindVariant(path, variant);
                if (directory != null)
                {
                    var config = JsonNode.Parse(File.ReadAllText(Path.Combine(directory, GenAiConfig)));
                    var file = config?["model"]?["decoder"]?["filename"]?.GetValue<string>();
                    if (file == null || !File.Exists(Path.Combine(directory, file)))
                    {
                        return $"The model file named by {GenAiConfig} is missing (still downloading?).";
                    }
                    var weights = ExternalDataFile(Path.Combine(directory, file));
                    if (weights.Required && !File.Exists(weights.Path))
                    {
                        return $"The external weights for '{file}' are missing (still downloading?).";
                    }
                    if (!File.Exists(Path.Combine(directory, "tokenizer.json")))
                    {
                        return "tokenizer.json is missing (still downloading?).";
                    }
                    return null;
                }

                if (onnxFile != null)
                {
                    var root = path;
                    if (!File.Exists(Path.Combine(root, "config.json")) || !File.Exists(Path.Combine(root, "tokenizer.json")))
                    {
                        return "config.json or tokenizer.json is missing (still downloading?).";
                    }
                    var data = ExternalDataFile(onnxFile);
                    if (data.Required && !File.Exists(data.Path))
                    {
                        return $"The external weights '{Path.GetFileName(data.Path)}' are missing (still downloading?).";
                    }
                    //Large exports split their weights into numbered files (model_q4.onnx_data, model_q4.onnx_data_1, ...).
                    int parts = ExpectedDataParts(root, onnxFile);
                    for (int part = 1; part < parts; part++)
                    {
                        var partFile = $"{onnxFile}_data_{part}";
                        if (!File.Exists(partFile))
                        {
                            return $"The external weights '{Path.GetFileName(partFile)}' are missing (still downloading?).";
                        }
                    }
                    return null;
                }

                return "No ONNX model was found in the folder.";
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        /// <summary>
        /// Finds (and if needed prepares) the folder to load the model from.
        /// </summary>
        public ResolvedModel Resolve(ModelDefinition definition)
        {
            var problem = CheckAvailability(definition);
            if (problem != null)
            {
                throw new ModelUnavailableException($"The model '{definition.Id}' is not available: {problem}");
            }

            var (directory, onnxFile) = FindVariant(definition.Path, definition.Variant);
            if (directory != null)
            {
                return new ResolvedModel(directory, Path.GetRelativePath(definition.Path, directory), false);
            }

            return Prepare(definition, onnxFile!);
        }

        /// <summary>
        /// Returns either a folder with a genai_config.json, or an .onnx file that needs a generated config.
        /// </summary>
        private static (string? Directory, string? OnnxFile) FindVariant(string root, string? variantName)
        {
            if (!string.IsNullOrWhiteSpace(variantName))
            {
                var variant = Path.Combine(root, variantName);
                if (variant.EndsWith(".onnx", StringComparison.OrdinalIgnoreCase))
                {
                    if (!File.Exists(variant)) throw new FileNotFoundException($"The model file does not exist (still downloading?): {variant}");
                    return (null, variant);
                }
                if (File.Exists(Path.Combine(variant, GenAiConfig)))
                {
                    return (variant, null);
                }
                throw new DirectoryNotFoundException($"The variant folder has no {GenAiConfig} (still downloading?): {variant}");
            }

            if (File.Exists(Path.Combine(root, GenAiConfig)))
            {
                return (root, null);
            }

            //Folders published for ONNX Runtime GenAI: prefer the accurate CPU int4 build.
            var candidates = Directory.EnumerateFiles(root, GenAiConfig, SearchOption.AllDirectories)
                .Where(o => !o.Contains($"{Path.DirectorySeparatorChar}.cache{Path.DirectorySeparatorChar}"))
                .Select(o => Path.GetDirectoryName(o)!)
                .OrderByDescending(ScoreVariantDirectory)
                .ToList();

            if (candidates.Count > 0 && ScoreVariantDirectory(candidates[0]) > 0)
            {
                return (candidates[0], null);
            }

            //Folders exported for transformers.js.
            var onnxDirectory = Path.Combine(root, "onnx");
            if (Directory.Exists(onnxDirectory))
            {
                foreach (var file in PreferredOnnxFiles)
                {
                    var path = Path.Combine(onnxDirectory, file);
                    if (File.Exists(path))
                    {
                        return (null, path);
                    }
                }
            }

            return (null, null);
        }

        private static int ScoreVariantDirectory(string directory)
        {
            var name = directory.ToLowerInvariant();
            int score = 0;
            if (name.Contains("cpu")) score += 100;
            if (name.Contains("acc-level-4")) score += 10;
            if (name.Contains("int4")) score += 5;
            if (name.Contains("cuda") || name.Contains("directml") || name.Contains("webgpu") || name.Contains("gpu")) score -= 1000;
            return score;
        }

        private static (string Path, bool Required) ExternalDataFile(string onnxFile)
        {
            foreach (var suffix in new[] { "_data", ".data" })
            {
                var candidate = onnxFile + suffix;
                if (File.Exists(candidate)) return (candidate, true);
            }
            //Small .onnx files are graphs whose weights live in an external file.
            var required = new FileInfo(onnxFile).Length < 50 * 1024 * 1024;
            return (onnxFile + "_data", required);
        }

        /// <summary>
        /// How many weight files a transformers.js export uses, from "use_external_data_format" in config.json
        /// (a count, or true for one); 0 when it does not say.
        /// </summary>
        private static int ExpectedDataParts(string root, string onnxFile)
        {
            try
            {
                var hf = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "config.json")));
                //Either one setting for every file, or a map of file name to setting.
                var format = hf?["transformers.js_config"]?["use_external_data_format"];
                var node = format is JsonObject files ? files[Path.GetFileName(onnxFile)] : format;
                return node?.GetValueKind() switch
                {
                    JsonValueKind.Number => node.GetValue<int>(),
                    JsonValueKind.True => 1,
                    _ => 0
                };
            }
            catch (JsonException)
            {
                return 0;
            }
        }

        /// <summary>
        /// The external weight files of an .onnx file: name.onnx_data, name.onnx_data_1, ... or name.onnx.data.
        /// </summary>
        private static IEnumerable<string> ExternalDataFiles(string onnxFile)
        {
            var name = Path.GetFileName(onnxFile);
            return Directory.EnumerateFiles(Path.GetDirectoryName(onnxFile)!, name + "*")
                .Where(o =>
                {
                    var suffix = Path.GetFileName(o)[name.Length..];
                    return suffix is "_data" or ".data" || (suffix.StartsWith("_data_", StringComparison.Ordinal) && suffix[6..].All(char.IsDigit));
                });
        }

        /// <summary>
        /// Builds a folder with a generated genai_config.json and hard links to the model and tokenizer files.
        /// </summary>
        private ResolvedModel Prepare(ModelDefinition definition, string onnxFile)
        {
            var target = Path.Combine(preparedRoot, SafeName(definition.Id));
            Directory.CreateDirectory(target);

            var files = new List<string> { onnxFile };
            files.AddRange(ExternalDataFiles(onnxFile));
            files.AddRange(TokenizerFiles.Select(o => Path.Combine(definition.Path, o)).Where(File.Exists));

            foreach (var source in files)
            {
                LinkOrCopy(source, Path.Combine(target, Path.GetFileName(source)));
            }

            var config = BuildGenAiConfig(definition.Path, definition.ContextLength, Path.GetFileName(onnxFile));
            File.WriteAllText(Path.Combine(target, GenAiConfig), config.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));

            _logger.LogInformation("Prepared {Model} from {File} in {Target}.", definition.Id, onnxFile, target);

            return new ResolvedModel(target, Path.GetRelativePath(definition.Path, onnxFile) + " (generated config)", true);
        }

        private static JsonObject BuildGenAiConfig(string root, int fallbackContextLength, string onnxFileName)
        {
            var hf = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "config.json")))!.AsObject();
            JsonObject? generation = null;
            var generationPath = Path.Combine(root, "generation_config.json");
            if (File.Exists(generationPath))
            {
                generation = JsonNode.Parse(File.ReadAllText(generationPath))!.AsObject();
            }

            int hidden = hf["hidden_size"]!.GetValue<int>();
            int heads = hf["num_attention_heads"]!.GetValue<int>();
            int headSize = hf["head_dim"]?.GetValue<int>() ?? hidden / heads;
            int contextLength = hf["max_position_embeddings"]?.GetValue<int>() ?? fallbackContextLength;

            var eos = new JsonArray();
            var eosNode = generation?["eos_token_id"] ?? hf["eos_token_id"];
            if (eosNode is JsonArray eosArray)
            {
                foreach (var id in eosArray) eos.Add(id!.GetValue<int>());
            }
            else if (eosNode != null)
            {
                eos.Add(eosNode.GetValue<int>());
            }

            int bos = (generation?["bos_token_id"] ?? hf["bos_token_id"])?.GetValue<int>() ?? 0;
            int pad = (generation?["pad_token_id"] ?? hf["pad_token_id"])?.GetValue<int>() ?? (eos.Count > 0 ? eos[0]!.GetValue<int>() : 0);

            return new JsonObject
            {
                ["model"] = new JsonObject
                {
                    ["bos_token_id"] = bos,
                    ["context_length"] = contextLength,
                    ["decoder"] = new JsonObject
                    {
                        ["session_options"] = new JsonObject
                        {
                            ["log_id"] = "onnxruntime-genai",
                            ["provider_options"] = new JsonArray()
                        },
                        ["filename"] = onnxFileName,
                        ["head_size"] = headSize,
                        ["hidden_size"] = hidden,
                        ["inputs"] = new JsonObject
                        {
                            ["input_ids"] = "input_ids",
                            ["attention_mask"] = "attention_mask",
                            ["position_ids"] = "position_ids",
                            ["past_key_names"] = "past_key_values.%d.key",
                            ["past_value_names"] = "past_key_values.%d.value"
                        },
                        ["outputs"] = new JsonObject
                        {
                            ["logits"] = "logits",
                            ["present_key_names"] = "present.%d.key",
                            ["present_value_names"] = "present.%d.value"
                        },
                        ["num_attention_heads"] = heads,
                        ["num_hidden_layers"] = hf["num_hidden_layers"]!.GetValue<int>(),
                        ["num_key_value_heads"] = hf["num_key_value_heads"]?.GetValue<int>() ?? heads
                    },
                    ["eos_token_id"] = eos,
                    ["pad_token_id"] = pad,
                    ["type"] = hf["model_type"]!.GetValue<string>(),
                    ["vocab_size"] = hf["vocab_size"]!.GetValue<int>()
                },
                ["search"] = new JsonObject
                {
                    ["do_sample"] = false,
                    ["max_length"] = contextLength,
                    ["min_length"] = 0,
                    ["num_beams"] = 1,
                    ["num_return_sequences"] = 1,
                    //Exports for transformers.js grow the KV cache by concatenation.
                    ["past_present_share_buffer"] = false,
                    ["repetition_penalty"] = 1.0,
                    ["temperature"] = 1.0,
                    ["top_k"] = 1,
                    ["top_p"] = 1.0
                }
            };
        }

        private static string SafeName(string id)
            => string.Concat(id.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.' ? c : '_'));

        private void LinkOrCopy(string source, string destination)
        {
            if (File.Exists(destination))
            {
                var s = new FileInfo(source);
                var d = new FileInfo(destination);
                if (s.Length == d.Length && d.LastWriteTimeUtc >= s.LastWriteTimeUtc.AddSeconds(-2))
                {
                    return;
                }
                File.Delete(destination);
            }

            if (OperatingSystem.IsWindows() && CreateHardLink(destination, source, IntPtr.Zero))
            {
                return;
            }

            _logger.LogInformation("Could not hard link {Source}; copying it instead.", source);
            File.Copy(source, destination, overwrite: true);
        }

        [LibraryImport("kernel32.dll", EntryPoint = "CreateHardLinkW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool CreateHardLink(string fileName, string existingFileName, IntPtr securityAttributes);
    }
}
