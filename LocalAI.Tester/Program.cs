using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LocalAI.Tester
{
    /// <summary>
    /// Tests every available model through the OpenAI compatible API.
    /// Structural problems (malformed JSON, leaked special tokens, broken streams, bad reasoning separation) are failures;
    /// a small model giving a wrong answer is only a warning.
    /// Usage: LocalAI.Tester [baseUrl] [modelFilter]
    /// </summary>
    public class Program
    {
        private static readonly string[] LeakMarkers =
        [
            "<|im_end|>", "<|im_start|>", "<|endoftext|>", "<|end|>", "<|user|>", "<|assistant|>", "<|system|>",
            "<think>", "</think>", "<tool_call>", "</tool_call>", "<|tool_call|>", "<|/tool_call|>", "<|tool|>", "<|/tool|>"
        ];

        private static readonly string[] BuiltInToolNames = ["read_file", "write_file", "list_files", "find_files", "grep"];

        private static HttpClient _http = null!;
        private static readonly List<Result> Results = [];
        private static string _model = string.Empty;
        private static string _reasoning = "none";

        private sealed record Result(string Model, string Test, string Outcome, string Detail, double Seconds);

        public static async Task<int> Main(string[] args)
        {
            var baseUrl = args.Length > 0 ? args[0].TrimEnd('/') : "http://localhost:5124";
            var filter = args.Length > 1 ? args[1] : null;
            _http = new HttpClient { BaseAddress = new Uri(baseUrl), Timeout = TimeSpan.FromMinutes(20) };

            Console.WriteLine($"LocalAI tester → {baseUrl}");

            var models = (await GetJson("/v1/models"))!["data"]!.AsArray();
            await SeedWorkspace();

            foreach (var model in models)
            {
                var id = model!["id"]!.GetValue<string>();
                if (filter != null && !id.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
                _model = id;

                if (model["available"]?.GetValue<bool>() != true)
                {
                    Record("available", "SKIP", model["status"]?.GetValue<string>() ?? "unavailable", 0);
                    continue;
                }

                var reasoning = model["reasoning"]!.GetValue<string>();
                _reasoning = reasoning;
                var tools = model["supports_tools"]!.GetValue<bool>();
                Console.WriteLine();
                Console.WriteLine($"=== {id} (reasoning: {reasoning}, tools: {tools}) ===");

                await Run("load", async () =>
                {
                    var load = await PostJson($"/api/models/{id}/load", new JsonObject());
                    return ("PASS", $"loaded in {load!["load_seconds"]} s from {load["source"]}");
                });

                await Run("basic", () => Basic());
                await Run("stream", () => StreamMatchesNonStream());
                if (reasoning != "none")
                {
                    await Run("reasoning on", () => Reasoning(thinking: true, stream: false));
                    await Run("reasoning on (stream)", () => Reasoning(thinking: true, stream: true));
                }
                if (reasoning == "toggle")
                {
                    await Run("reasoning off", () => Reasoning(thinking: false, stream: false));
                    await Run("reasoning off (stream)", () => Reasoning(thinking: false, stream: true));
                }
                await Run("json_object", () => JsonObjectMode(stream: false, thinking: false));
                await Run("json_schema (stream)", () => JsonSchemaMode(stream: true, thinking: false));
                if (reasoning != "none")
                {
                    await Run("json_schema + reasoning", () => JsonSchemaMode(stream: false, thinking: true));
                }
                await Run("multi-turn context", () => MultiTurn());
                await Run("compact endpoint", () => CompactEndpoint());
                await Run("auto compaction", () => AutoCompaction());
                if (tools)
                {
                    await Run("tool call + result", () => ToolRoundTrip(stream: false));
                    await Run("tool call (stream)", () => ToolRoundTrip(stream: true));
                    await Run("tool_choice forced", () => ForcedTool());
                }
                else
                {
                    await Run("tools rejected", () => ToolsRejected());
                }

                await PostJson($"/api/models/{id}/unload", new JsonObject());
            }

            _model = "(server)";
            await Run("error: unknown model", () => ExpectError(new JsonObject { ["model"] = "nope", ["messages"] = Messages(("user", "hi")) }, 404, "model_not_found"));
            await Run("error: bad temperature", () => ExpectError(new JsonObject
            {
                ["model"] = models[0]!["id"]!.GetValue<string>(),
                ["messages"] = Messages(("user", "hi")),
                ["temperature"] = 5
            }, 400, null));

            PrintSummary();
            return Results.Any(o => o.Outcome == "FAIL") ? 1 : 0;
        }

        #region Tests.

        private static async Task<(string, string)> Basic()
        {
            var response = await Chat(new JsonObject
            {
                ["messages"] = Messages(("user", "Reply with exactly the word PONG and nothing else.")),
                ["temperature"] = 0,
                ["max_tokens"] = 300,
                ["enable_thinking"] = false
            });

            var problems = new List<string>();
            CheckCompletionShape(response, problems);
            var message = response["choices"]![0]!["message"]!;
            var content = message["content"]?.GetValue<string>() ?? string.Empty;
            CheckClean(content, "content", problems);
            if (content.Trim().Length == 0) problems.Add("empty content");
            if (problems.Count > 0) return ("FAIL", string.Join("; ", problems));

            return content.Contains("PONG", StringComparison.OrdinalIgnoreCase)
                ? ("PASS", Quote(content))
                : ("WARN", $"did not say PONG: {Quote(content)}");
        }

        private static async Task<(string, string)> StreamMatchesNonStream()
        {
            var body = new JsonObject
            {
                ["messages"] = Messages(("user", "Name three planets of the solar system, comma separated.")),
                ["temperature"] = 0,
                ["max_tokens"] = 120,
                ["enable_thinking"] = false
            };
            var whole = await Chat(body.DeepClone().AsObject());
            var expected = whole["choices"]![0]!["message"]!["content"]?.GetValue<string>() ?? string.Empty;

            var stream = await ChatStream(body);
            var problems = new List<string>(stream.Problems);
            CheckClean(stream.Content, "streamed content", problems);
            if (stream.Content.Trim().Length == 0) problems.Add($"empty content (finish {stream.FinishReason})");
            if (stream.Content != expected)
            {
                problems.Add($"streamed text differs from the non-streamed text: {Quote(stream.Content)} vs {Quote(expected)}");
            }
            return problems.Count > 0
                ? ("FAIL", string.Join("; ", problems))
                : ("PASS", $"{stream.Chunks} chunks, identical to non-streamed: {Quote(stream.Content)}");
        }

        private static async Task<(string, string)> Reasoning(bool thinking, bool stream)
        {
            var body = new JsonObject
            {
                ["messages"] = Messages(("user", "What is 12 multiplied by 13? Give the final number.")),
                ["temperature"] = 0,
                ["max_tokens"] = 3000,
                ["enable_thinking"] = thinking
            };

            string content, reasoning, finish;
            var problems = new List<string>();
            if (stream)
            {
                var result = await ChatStream(body);
                problems.AddRange(result.Problems);
                content = result.Content;
                reasoning = result.Reasoning;
                finish = result.FinishReason ?? "";
                if (result.ReasoningAfterContent) problems.Add("reasoning arrived after content had started");
            }
            else
            {
                var response = await Chat(body);
                CheckCompletionShape(response, problems);
                var message = response["choices"]![0]!["message"]!;
                content = message["content"]?.GetValue<string>() ?? string.Empty;
                reasoning = message["reasoning_content"]?.GetValue<string>() ?? string.Empty;
                finish = response["choices"]![0]!["finish_reason"]!.GetValue<string>();
                var reasoningTokens = response["usage"]?["completion_tokens_details"]?["reasoning_tokens"]?.GetValue<int>() ?? 0;
                if (thinking && reasoningTokens == 0) problems.Add("usage.completion_tokens_details.reasoning_tokens is 0");
                if (!thinking && reasoningTokens != 0) problems.Add($"reasoning_tokens is {reasoningTokens} with thinking off");
            }

            CheckClean(content, "content", problems);
            CheckClean(reasoning, "reasoning_content", problems);
            if (thinking && reasoning.Trim().Length == 0) problems.Add("no reasoning_content with thinking on");
            if (!thinking && reasoning.Length > 0) problems.Add("reasoning_content present with thinking off");
            if (finish == "length") problems.Add("ran out of tokens");
            else if (content.Trim().Length == 0) problems.Add("no content after the reasoning");
            if (problems.Count > 0) return ("FAIL", string.Join("; ", problems));

            return content.Contains("156")
                ? ("PASS", $"reasoning {reasoning.Length} chars, answer {Quote(content)}")
                : ("WARN", $"answer is not 156: {Quote(content)}");
        }

        private static async Task<(string, string)> JsonObjectMode(bool stream, bool thinking)
        {
            var body = new JsonObject
            {
                ["messages"] = Messages(("user", "Describe a fictional person as a JSON object with the keys name (string) and age (number).")),
                ["temperature"] = 0,
                ["max_tokens"] = 300,
                ["enable_thinking"] = thinking,
                ["response_format"] = new JsonObject { ["type"] = "json_object" }
            };
            var (content, _, problems) = await ContentOf(body, stream);
            if (problems.Count > 0) return ("FAIL", string.Join("; ", problems));

            try
            {
                var node = JsonNode.Parse(content);
                if (node is not JsonObject) return ("FAIL", $"not a JSON object: {Quote(content)}");
                return ("PASS", Quote(content));
            }
            catch (JsonException ex)
            {
                return ("FAIL", $"invalid JSON ({ex.Message}): {Quote(content)}");
            }
        }

        private static async Task<(string, string)> JsonSchemaMode(bool stream, bool thinking)
        {
            var schema = JsonNode.Parse("""
                {"type":"object","properties":{
                  "city":{"type":"string"},
                  "country":{"type":"string"},
                  "population_millions":{"type":"number"}
                },"required":["city","country","population_millions"],"additionalProperties":false}
                """)!;
            var body = new JsonObject
            {
                ["messages"] = Messages(("user", "Give the capital of Japan with its country and approximate population in millions.")),
                ["temperature"] = 0,
                ["max_tokens"] = 3000,
                ["enable_thinking"] = thinking,
                ["response_format"] = new JsonObject
                {
                    ["type"] = "json_schema",
                    ["json_schema"] = new JsonObject { ["name"] = "capital", ["schema"] = schema, ["strict"] = true }
                }
            };
            var (content, reasoning, problems) = await ContentOf(body, stream);
            if (thinking && reasoning.Trim().Length == 0) problems.Add("no reasoning with thinking on");
            if (problems.Count > 0) return ("FAIL", string.Join("; ", problems));

            try
            {
                if (JsonNode.Parse(content) is not JsonObject obj) return ("FAIL", $"not a JSON object: {Quote(content)}");
                if (obj["city"]?.GetValueKind() != JsonValueKind.String) return ("FAIL", $"city missing or not a string: {Quote(content)}");
                if (obj["country"]?.GetValueKind() != JsonValueKind.String) return ("FAIL", $"country missing or not a string: {Quote(content)}");
                if (obj["population_millions"]?.GetValueKind() != JsonValueKind.Number) return ("FAIL", $"population_millions missing or not a number: {Quote(content)}");
                if (obj.Count != 3) return ("FAIL", $"extra properties: {Quote(content)}");
                var detail = (thinking ? $"reasoning {reasoning.Length} chars, " : "") + Quote(content);
                return obj["city"]!.GetValue<string>().Contains("Tokyo", StringComparison.OrdinalIgnoreCase)
                    ? ("PASS", detail)
                    : ("WARN", $"valid, but the city is not Tokyo: {detail}");
            }
            catch (JsonException ex)
            {
                return ("FAIL", $"invalid JSON ({ex.Message}): {Quote(content)}");
            }
        }

        private static async Task<(string, string)> MultiTurn()
        {
            var messages = Messages(("user", "My favourite colour is teal and my cat is called Biscuit. Just say OK."));
            var first = await Chat(new JsonObject { ["messages"] = messages.DeepClone(), ["temperature"] = 0, ["max_tokens"] = 1500, ["enable_thinking"] = false });
            var reply = first["choices"]![0]!["message"]!["content"]?.GetValue<string>() ?? string.Empty;
            messages.Add(new JsonObject { ["role"] = "assistant", ["content"] = reply });
            messages.Add(new JsonObject { ["role"] = "user", ["content"] = "What is my cat called?" });

            var second = await Chat(new JsonObject { ["messages"] = messages, ["temperature"] = 0, ["max_tokens"] = 1500, ["enable_thinking"] = false });
            var problems = new List<string>();
            CheckCompletionShape(second, problems);
            var answer = second["choices"]![0]!["message"]!["content"]?.GetValue<string>() ?? string.Empty;
            CheckClean(answer, "content", problems);
            if (problems.Count > 0) return ("FAIL", string.Join("; ", problems));
            return answer.Contains("Biscuit", StringComparison.OrdinalIgnoreCase)
                ? ("PASS", Quote(answer))
                : ("WARN", $"did not recall Biscuit: {Quote(answer)}");
        }

        /// <summary>A conversation of about 2,500 tokens with a fact at the start.</summary>
        private static JsonArray LongConversation()
        {
            var messages = Messages(("user", "Important: the vault code is 4417. Please remember it. Reply OK."), ("assistant", "OK, the vault code is 4417."));
            string[] topics = ["the history of bridges", "how bees make honey", "the water cycle", "why the sky is blue",
                "how trains are powered", "the rules of chess", "how bread rises", "volcanoes"];
            foreach (var topic in topics)
            {
                messages.Add(new JsonObject { ["role"] = "user", ["content"] = $"Tell me about {topic}." });
                messages.Add(new JsonObject
                {
                    ["role"] = "assistant",
                    ["content"] = string.Join(" ", Enumerable.Repeat($"Here is some information about {topic}, explained step by step with examples and details.", 6))
                });
            }
            return messages;
        }

        private static async Task<(string, string)> CompactEndpoint()
        {
            var messages = LongConversation();
            var info = await PostJson("/v1/context/compact", new JsonObject
            {
                ["model"] = _model,
                ["messages"] = messages.DeepClone(),
                ["compaction"] = new JsonObject { ["keep_recent"] = 2, ["max_summary_tokens"] = 256 }
            });

            var problems = new List<string>();
            if (info!["applied"]?.GetValue<bool>() != true) problems.Add("not applied");
            int summarized = info["summarized_messages"]?.GetValue<int>() ?? 0;
            int before = info["tokens_before"]?.GetValue<int>() ?? 0;
            int after = info["tokens_after"]?.GetValue<int>() ?? 0;
            if (summarized == 0) problems.Add("no messages summarized");
            if (after >= before) problems.Add($"tokens did not shrink ({before} → {after})");
            var compacted = info["messages"]!.AsArray();
            var summary = compacted.FirstOrDefault(o => o!["role"]!.GetValue<string>() == "system"
                && o["content"]!.GetValue<string>().StartsWith("[Summary of the earlier conversation]"));
            if (summary == null) problems.Add("no summary message");
            var summaryText = info["summary"]?.GetValue<string>() ?? string.Empty;
            if (summaryText.Trim().Length == 0) problems.Add("empty summary");
            CheckClean(summaryText, "summary", problems);
            if (compacted.Last()!["role"]!.GetValue<string>() != "assistant") problems.Add("the most recent message was not kept last");
            if (problems.Count > 0) return ("FAIL", string.Join("; ", problems));

            var detail = $"{summarized} messages → summary, {before} → {after} tokens";
            return summaryText.Contains("4417")
                ? ("PASS", $"{detail}; summary kept the vault code")
                : ("WARN", $"{detail}; summary lost the vault code: {Quote(summaryText)}");
        }

        private static async Task<(string, string)> AutoCompaction()
        {
            var messages = LongConversation();
            messages.Add(new JsonObject { ["role"] = "user", ["content"] = "What is the vault code?" });

            var stream = await ChatStream(new JsonObject
            {
                ["messages"] = messages,
                ["temperature"] = 0,
                ["max_tokens"] = 1500,
                ["enable_thinking"] = false,
                //A low threshold forces compaction for this conversation.
                ["compaction"] = new JsonObject { ["enabled"] = true, ["threshold"] = 0.1, ["keep_recent"] = 3, ["max_summary_tokens"] = 256 }
            });

            var problems = new List<string>(stream.Problems);
            if (stream.Compaction == null) problems.Add("no compaction chunk in the stream");
            else if (stream.Compaction["applied"]?.GetValue<bool>() != true) problems.Add("compaction chunk says not applied");
            CheckClean(stream.Content, "content", problems);
            if (stream.Content.Trim().Length == 0) problems.Add("empty answer");
            if (problems.Count > 0) return ("FAIL", string.Join("; ", problems));

            var detail = $"{stream.Compaction!["tokens_before"]} → {stream.Compaction["tokens_after"]} tokens, answer {Quote(stream.Content)}";
            return stream.Content.Contains("4417") ? ("PASS", detail) : ("WARN", $"answer lost the code: {detail}");
        }

        private static async Task<(string, string)> ToolRoundTrip(bool stream)
        {
            var messages = Messages(
                ("system", "You can use tools to look at files in a workspace. Paths are relative to the workspace root."),
                ("user", "Which files are in the notes folder of the workspace? Use a tool to find out."));
            var body = new JsonObject
            {
                ["messages"] = messages.DeepClone(),
                ["temperature"] = 0,
                ["max_tokens"] = 1500,
                ["enable_thinking"] = false,
                ["builtin_tools"] = true
            };

            var problems = new List<string>();
            JsonArray calls;
            string content;
            string finish;
            if (stream)
            {
                var result = await ChatStream(body);
                problems.AddRange(result.Problems);
                calls = result.ToolCalls;
                content = result.Content;
                finish = result.FinishReason ?? "";
            }
            else
            {
                var response = await Chat(body);
                CheckCompletionShape(response, problems);
                var message = response["choices"]![0]!["message"]!;
                calls = message["tool_calls"]?.AsArray() ?? [];
                content = message["content"]?.GetValue<string>() ?? string.Empty;
                finish = response["choices"]![0]!["finish_reason"]!.GetValue<string>();
            }

            CheckClean(content, "content", problems);
            if (calls.Count == 0)
            {
                problems.Add($"no tool call (finish {finish}): {Quote(content)}");
                return ("FAIL", string.Join("; ", problems));
            }
            if (finish != "tool_calls") problems.Add($"finish_reason is {finish}, not tool_calls");
            foreach (var call in calls)
            {
                if (!(call!["id"]?.GetValue<string>() ?? "").StartsWith("call_")) problems.Add("tool call id missing");
                if (call["type"]?.GetValue<string>() != "function") problems.Add("tool call type is not function");
                var name = call["function"]?["name"]?.GetValue<string>() ?? "";
                if (!BuiltInToolNames.Contains(name)) problems.Add($"unknown tool {name}");
                var arguments = call["function"]?["arguments"]?.GetValue<string>() ?? "";
                try { if (JsonNode.Parse(arguments) is not JsonObject) problems.Add($"arguments are not an object: {arguments}"); }
                catch (JsonException) { problems.Add($"arguments are not JSON: {arguments}"); }
            }
            if (problems.Count > 0) return ("FAIL", string.Join("; ", problems));

            //Run the tools and send the results back.
            messages.Add(new JsonObject { ["role"] = "assistant", ["content"] = null, ["tool_calls"] = calls.DeepClone() });
            foreach (var call in calls)
            {
                var executed = await PostJson("/api/tools/execute", new JsonObject
                {
                    ["name"] = call!["function"]!["name"]!.GetValue<string>(),
                    ["arguments"] = call["function"]!["arguments"]!.GetValue<string>()
                });
                messages.Add(new JsonObject
                {
                    ["role"] = "tool",
                    ["tool_call_id"] = call["id"]!.GetValue<string>(),
                    ["content"] = executed!["content"]!.GetValue<string>()
                });
            }

            var final = await Chat(new JsonObject
            {
                ["messages"] = messages,
                ["temperature"] = 0,
                ["max_tokens"] = 1500,
                ["enable_thinking"] = false,
                ["builtin_tools"] = true
            });
            CheckCompletionShape(final, problems);
            var finalMessage = final["choices"]![0]!["message"]!;
            var answer = finalMessage["content"]?.GetValue<string>() ?? string.Empty;
            CheckClean(answer, "final content", problems);
            if (problems.Count > 0) return ("FAIL", string.Join("; ", problems));

            var callText = string.Join(", ", calls.Select(o => $"{o!["function"]!["name"]}({o["function"]!["arguments"]})"));
            if (finalMessage["tool_calls"] is JsonArray more && more.Count > 0)
                return ("WARN", $"{callText}; then asked for more tools instead of answering");
            return answer.Contains("project.md", StringComparison.OrdinalIgnoreCase)
                ? ("PASS", $"{callText} → {Quote(answer)}")
                : ("WARN", $"{callText} → answer does not mention project.md: {Quote(answer)}");
        }

        private static async Task<(string, string)> ForcedTool()
        {
            var response = await Chat(new JsonObject
            {
                ["messages"] = Messages(("user", "Find where the deadline is mentioned in the workspace.")),
                ["temperature"] = 0,
                ["max_tokens"] = 500,
                ["builtin_tools"] = true,
                ["tool_choice"] = new JsonObject { ["type"] = "function", ["function"] = new JsonObject { ["name"] = "grep" } }
            });
            var problems = new List<string>();
            CheckCompletionShape(response, problems);
            var calls = response["choices"]![0]!["message"]!["tool_calls"]?.AsArray();
            if (calls == null || calls.Count == 0) return ("FAIL", "no tool call with a forced tool_choice");
            var call = calls[0]!["function"]!;
            if (call["name"]!.GetValue<string>() != "grep") problems.Add($"called {call["name"]} instead of grep");
            try
            {
                var arguments = JsonNode.Parse(call["arguments"]!.GetValue<string>());
                if (arguments?["pattern"] == null) problems.Add($"no pattern argument: {call["arguments"]}");
            }
            catch (JsonException) { problems.Add($"arguments are not JSON: {call["arguments"]}"); }
            return problems.Count > 0 ? ("FAIL", string.Join("; ", problems)) : ("PASS", $"grep({call["arguments"]})");
        }

        private static async Task<(string, string)> ToolsRejected()
        {
            var response = await _http.PostAsync("/v1/chat/completions", JsonBody(new JsonObject
            {
                ["model"] = _model,
                ["messages"] = Messages(("user", "hi")),
                ["builtin_tools"] = true
            }));
            var text = await response.Content.ReadAsStringAsync();
            return response.StatusCode == HttpStatusCode.BadRequest && text.Contains("\"error\"")
                ? ("PASS", "400: " + JsonNode.Parse(text)!["error"]!["message"])
                : ("FAIL", $"expected a 400 error, got {(int)response.StatusCode}: {text}");
        }

        private static async Task<(string, string)> ExpectError(JsonObject body, int status, string? code)
        {
            var response = await _http.PostAsync("/v1/chat/completions", JsonBody(body));
            var text = await response.Content.ReadAsStringAsync();
            var error = JsonNode.Parse(text)?["error"];
            if ((int)response.StatusCode != status) return ("FAIL", $"expected {status}, got {(int)response.StatusCode}: {text}");
            if (error?["message"] == null || error["type"] == null) return ("FAIL", $"not an OpenAI error object: {text}");
            if (code != null && error["code"]?.GetValue<string>() != code) return ("FAIL", $"expected code {code}: {text}");
            return ("PASS", $"{status}: {error["message"]}");
        }

        #endregion

        #region Checks.

        private static void CheckCompletionShape(JsonNode response, List<string> problems)
        {
            if (response["error"] != null) { problems.Add($"error: {response["error"]!["message"]}"); return; }
            if (!(response["id"]?.GetValue<string>() ?? "").StartsWith("chatcmpl-")) problems.Add("id does not start with chatcmpl-");
            if (response["object"]?.GetValue<string>() != "chat.completion") problems.Add("object is not chat.completion");
            if (response["model"]?.GetValue<string>() != _model) problems.Add("model does not match");
            var choices = response["choices"]?.AsArray();
            if (choices == null || choices.Count != 1) { problems.Add("expected exactly one choice"); return; }
            if (choices[0]!["message"]?["role"]?.GetValue<string>() != "assistant") problems.Add("role is not assistant");
            var finish = choices[0]!["finish_reason"]?.GetValue<string>();
            if (finish is not ("stop" or "length" or "tool_calls")) problems.Add($"bad finish_reason {finish}");
            var usage = response["usage"];
            if (usage == null) problems.Add("no usage");
            else if (usage["total_tokens"]!.GetValue<int>() != usage["prompt_tokens"]!.GetValue<int>() + usage["completion_tokens"]!.GetValue<int>())
                problems.Add("usage totals do not add up");
        }

        private static void CheckClean(string text, string what, List<string> problems)
        {
            foreach (var marker in LeakMarkers)
            {
                if (text.Contains(marker, StringComparison.Ordinal)) problems.Add($"{what} contains {marker}");
            }
            if (text.Contains('�')) problems.Add($"{what} contains a replacement character (broken UTF-8)");
        }

        #endregion

        #region HTTP.

        private sealed class StreamResult
        {
            public string Content = string.Empty;
            public string Reasoning = string.Empty;
            public string? FinishReason;
            public int Chunks;
            public bool ReasoningAfterContent;
            public JsonNode? Compaction;
            public JsonNode? Usage;
            public JsonArray ToolCalls = [];
            public List<string> Problems = [];
        }

        private static async Task<StreamResult> ChatStream(JsonObject body)
        {
            body["model"] = _model;
            Budget(body);
            body["stream"] = true;
            body["stream_options"] = new JsonObject { ["include_usage"] = true };

            var result = new StreamResult();
            using var request = new HttpRequestMessage(HttpMethod.Post, "/v1/chat/completions") { Content = JsonBody(body) };
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
            if (!response.IsSuccessStatusCode)
            {
                result.Problems.Add($"HTTP {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
                return result;
            }
            if (response.Content.Headers.ContentType?.MediaType != "text/event-stream") result.Problems.Add("content type is not text/event-stream");

            using var stream = await response.Content.ReadAsStreamAsync();
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var content = new StringBuilder();
            var reasoning = new StringBuilder();
            bool sawDone = false, sawRole = false;
            int finishCount = 0;
            string? id = null;

            string? line;
            while ((line = await reader.ReadLineAsync()) != null)
            {
                if (line.Length == 0) continue;
                if (!line.StartsWith("data: ")) { result.Problems.Add($"unexpected line: {line}"); continue; }
                var payload = line[6..];
                if (payload == "[DONE]") { sawDone = true; continue; }
                if (sawDone) result.Problems.Add("data after [DONE]");

                JsonNode chunk;
                try { chunk = JsonNode.Parse(payload)!; }
                catch (JsonException) { result.Problems.Add($"chunk is not JSON: {payload}"); continue; }

                if (chunk["error"] != null) { result.Problems.Add($"error chunk: {chunk["error"]!["message"]}"); continue; }
                result.Chunks++;
                if (chunk["object"]?.GetValue<string>() != "chat.completion.chunk") result.Problems.Add("chunk object is not chat.completion.chunk");
                var chunkId = chunk["id"]?.GetValue<string>();
                if (id == null) id = chunkId;
                else if (chunkId != id) result.Problems.Add("chunk ids differ");
                if (chunk["compaction"] != null) result.Compaction = chunk["compaction"];
                if (chunk["usage"] is JsonObject usage) result.Usage = usage;

                var choices = chunk["choices"]!.AsArray();
                if (choices.Count == 0) continue;
                var choice = choices[0]!;
                var delta = choice["delta"]!;
                if (delta["role"]?.GetValue<string>() == "assistant") sawRole = true;
                if (delta["reasoning_content"]?.GetValue<string>() is string r)
                {
                    if (content.Length > 0) result.ReasoningAfterContent = true;
                    reasoning.Append(r);
                }
                if (delta["content"]?.GetValue<string>() is string c) content.Append(c);
                if (delta["tool_calls"] is JsonArray calls)
                {
                    foreach (var call in calls) result.ToolCalls.Add(call!.DeepClone());
                }
                if (choice["finish_reason"]?.GetValue<string>() is string finish)
                {
                    finishCount++;
                    result.FinishReason = finish;
                }
            }

            if (!sawRole) result.Problems.Add("no role delta");
            if (!sawDone) result.Problems.Add("no [DONE]");
            if (finishCount != 1) result.Problems.Add($"{finishCount} finish_reason chunks (expected 1)");
            if (result.Usage == null) result.Problems.Add("no usage chunk although include_usage was set");
            result.Content = content.ToString();
            result.Reasoning = reasoning.ToString();
            return result;
        }

        private static async Task<(string Content, string Reasoning, List<string> Problems)> ContentOf(JsonObject body, bool stream)
        {
            var problems = new List<string>();
            if (stream)
            {
                var result = await ChatStream(body);
                problems.AddRange(result.Problems);
                CheckClean(result.Content, "content", problems);
                CheckClean(result.Reasoning, "reasoning_content", problems);
                if (result.FinishReason == "length") problems.Add("ran out of tokens");
                return (result.Content, result.Reasoning, problems);
            }

            var response = await Chat(body);
            CheckCompletionShape(response, problems);
            var message = response["choices"]?[0]?["message"];
            var content = message?["content"]?.GetValue<string>() ?? string.Empty;
            var reasoning = message?["reasoning_content"]?.GetValue<string>() ?? string.Empty;
            CheckClean(content, "content", problems);
            CheckClean(reasoning, "reasoning_content", problems);
            if (response["choices"]?[0]?["finish_reason"]?.GetValue<string>() == "length") problems.Add("ran out of tokens");
            return (content, reasoning, problems);
        }

        /// <summary>
        /// Models that always reason need room to think before they answer, and with greedy decoding they tend to
        /// go round in circles, so they sample at their recommended temperature with a fixed seed (still reproducible).
        /// </summary>
        private static void Budget(JsonObject body)
        {
            if (_reasoning != "always") return;
            if ((body["max_tokens"]?.GetValue<int>() ?? 0) < 4096) body["max_tokens"] = 4096;
            if (body["temperature"] is JsonNode temperature && double.Parse(temperature.ToJsonString(), System.Globalization.CultureInfo.InvariantCulture) == 0)
            {
                body["temperature"] = 0.8;
                body["top_p"] = 0.95;
                body["seed"] ??= 42;
            }
        }

        private static async Task<JsonNode> Chat(JsonObject body)
        {
            body["model"] = _model;
            Budget(body);
            body["stream"] = false;
            var response = await _http.PostAsync("/v1/chat/completions", JsonBody(body));
            var text = await response.Content.ReadAsStringAsync();
            return JsonNode.Parse(text) ?? new JsonObject { ["error"] = new JsonObject { ["message"] = "empty response" } };
        }

        private static async Task<JsonNode?> GetJson(string url) => JsonNode.Parse(await _http.GetStringAsync(url));

        private static async Task<JsonNode?> PostJson(string url, JsonNode body)
        {
            var response = await _http.PostAsync(url, JsonBody(body));
            var text = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode) throw new InvalidOperationException($"{url}: HTTP {(int)response.StatusCode}: {text}");
            return JsonNode.Parse(text);
        }

        private static StringContent JsonBody(JsonNode body) => new(body.ToJsonString(), Encoding.UTF8, "application/json");

        private static JsonArray Messages(params (string Role, string Content)[] messages)
        {
            var array = new JsonArray();
            foreach (var (role, content) in messages) array.Add(new JsonObject { ["role"] = role, ["content"] = content });
            return array;
        }

        private static async Task SeedWorkspace()
        {
            await PostJson("/api/tools/execute", new JsonObject
            {
                ["name"] = "write_file",
                ["arguments"] = new JsonObject
                {
                    ["path"] = "notes/project.md",
                    ["content"] = "# Project Falcon\nOwner: Dana Reyes\nDeadline: 2027-03-01\nStatus: on track\n"
                }
            });
        }

        #endregion

        #region Reporting.

        private static async Task Run(string test, Func<Task<(string Outcome, string Detail)>> body)
        {
            var stopwatch = Stopwatch.StartNew();
            string outcome, detail;
            try
            {
                (outcome, detail) = await body();
            }
            catch (Exception ex)
            {
                (outcome, detail) = ("FAIL", $"{ex.GetType().Name}: {ex.Message}");
            }
            Record(test, outcome, detail, stopwatch.Elapsed.TotalSeconds);
        }

        private static void Record(string test, string outcome, string detail, double seconds)
        {
            Results.Add(new Result(_model, test, outcome, detail, seconds));
            var color = outcome switch { "PASS" => ConsoleColor.Green, "WARN" => ConsoleColor.Yellow, "SKIP" => ConsoleColor.DarkGray, _ => ConsoleColor.Red };
            Console.ForegroundColor = color;
            Console.Write($"  {outcome,-4}");
            Console.ResetColor();
            Console.WriteLine($" {test,-26} {seconds,6:0.0}s  {Shorten(detail, 220)}");
        }

        private static void PrintSummary()
        {
            Console.WriteLine();
            Console.WriteLine("=== Summary ===");
            foreach (var group in Results.GroupBy(o => o.Model))
            {
                var counts = string.Join(", ", group.GroupBy(o => o.Outcome).Select(o => $"{o.Count()} {o.Key}"));
                Console.WriteLine($"  {group.Key,-28} {counts}");
            }
            var failures = Results.Where(o => o.Outcome == "FAIL").ToList();
            Console.WriteLine(failures.Count == 0 ? "No failures." : $"{failures.Count} failure(s).");
        }

        private static string Quote(string text) => $"\"{Shorten(text.Replace("\n", "\\n"), 140)}\"";

        private static string Shorten(string text, int max) => text.Length <= max ? text : text[..max] + "…";

        #endregion
    }
}
