using LocalAI.Core.Chat;
using LocalAI.Core.Inference;
using LocalAI.Server.Data.Models;
using LocalAI.Server.Data.Repositories;
using LocalAI.Server.Inference;
using LocalAI.Server.OpenAi;
using System.Text;
using System.Text.Json;

namespace LocalAI.Server.Endpoints
{
    /// <summary>
    /// The OpenAI compatible API: /v1/models, /v1/chat/completions, plus /v1/context/* for context management.
    /// </summary>
    public static class OpenAiEndpoints
    {
        public static void MapOpenAiEndpoints(this WebApplication app)
        {
            var v1 = app.MapGroup("/v1");

            v1.MapGet("/models", (ModelProfileRepository profiles, ModelLocator locator, ModelManager manager) =>
                Results.Json(new ModelList { Data = profiles.List().Where(o => o.IsEnabled).Select(o => ToModelInfo(o, locator, manager)).ToList() },
                    ApiJson.Options));

            v1.MapGet("/models/{**id}", (string id, ModelProfileRepository profiles, ModelLocator locator, ModelManager manager) =>
            {
                var profile = profiles.Get(id);
                return profile == null
                    ? Error(StatusCodes.Status404NotFound, $"The model '{id}' does not exist.", "invalid_request_error", "model_not_found", "model")
                    : Results.Json(ToModelInfo(profile, locator, manager), ApiJson.Options);
            });

            v1.MapPost("/chat/completions", ChatCompletionsAsync);

            v1.MapPost("/context/compact", async (HttpContext http, ChatService chat) =>
            {
                var request = await ReadAsync<ContextRequest>(http);
                if (request.Error != null) return request.Error;
                try
                {
                    return Results.Json(await chat.CompactAsync(request.Value!, http.RequestAborted), ApiJson.Options);
                }
                catch (Exception ex) when (ToError(ex) is IResult error)
                {
                    return error;
                }
            });

            v1.MapPost("/context/tokens", async (HttpContext http, ChatService chat) =>
            {
                var request = await ReadAsync<ContextRequest>(http);
                if (request.Error != null) return request.Error;
                try
                {
                    return Results.Json(await chat.CountAsync(request.Value!, http.RequestAborted), ApiJson.Options);
                }
                catch (Exception ex) when (ToError(ex) is IResult error)
                {
                    return error;
                }
            });
        }

        public static ModelInfo ToModelInfo(ModelProfile profile, ModelLocator locator, ModelManager manager)
        {
            var problem = locator.CheckAvailability(profile.Path, profile.Variant);
            return new ModelInfo
            {
                Id = profile.Id,
                Created = 0,
                DisplayName = profile.DisplayName,
                Description = profile.Description,
                ContextLength = profile.ContextLength,
                DefaultMaxTokens = profile.DefaultMaxTokens,
                Reasoning = profile.ReasoningMode.ToString().ToLowerInvariant(),
                SupportsTools = profile.SupportsTools(),
                Available = problem == null,
                Loaded = manager.IsLoaded(profile.Id),
                Status = problem ?? "ready",
                Defaults = new ModelDefaults
                {
                    Temperature = profile.Temperature,
                    TopP = profile.TopP,
                    TopK = profile.TopK,
                    RepetitionPenalty = profile.RepetitionPenalty,
                    SystemPromptId = profile.SystemPromptId,
                    CompactionPromptId = profile.CompactionPromptId
                }
            };
        }

        private static async Task ChatCompletionsAsync(HttpContext http, ChatService chat)
        {
            var parsed = await ReadAsync<ChatCompletionRequest>(http);
            if (parsed.Error != null)
            {
                await parsed.Error.ExecuteAsync(http);
                return;
            }
            var request = parsed.Value!;

            var id = $"chatcmpl-{Guid.NewGuid():N}";
            var created = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var cancellationToken = http.RequestAborted;

            if (!request.Stream)
            {
                var content = new StringBuilder();
                var reasoning = new StringBuilder();
                CompactionInfo? compaction = null;
                GenerationStats? stats = null;
                var toolCalls = new List<ToolCall>();

                try
                {
                    await foreach (var item in chat.RunAsync(request, cancellationToken))
                    {
                        switch (item)
                        {
                            case CompactionItem c: compaction = c.Info; break;
                            case TextItem { Event.Kind: ChatEventKind.Reasoning } t: reasoning.Append(t.Event.Text); break;
                            case TextItem { Event.Kind: ChatEventKind.ToolCall } t: toolCalls.Add(t.Event.Call!); break;
                            case TextItem t: content.Append(t.Event.Text); break;
                            case DoneItem d: stats = d.Stats; break;
                        }
                    }
                }
                catch (Exception ex) when (ToError(ex) is IResult error)
                {
                    await error.ExecuteAsync(http);
                    return;
                }

                var response = new ChatCompletionResponse
                {
                    Id = id,
                    Created = created,
                    Model = request.Model,
                    Choices =
                    [
                        new ChatChoice
                        {
                            Index = 0,
                            Message = new ChatMessage("assistant", toolCalls.Count > 0 && content.Length == 0 ? null : content.ToString())
                            {
                                ReasoningContent = reasoning.Length > 0 ? reasoning.ToString() : null,
                                ToolCalls = toolCalls.Count > 0 ? toolCalls : null
                            },
                            FinishReason = stats?.FinishReason ?? "stop"
                        }
                    ],
                    Usage = ToUsage(stats),
                    Compaction = compaction,
                    Timings = ToTimings(stats)
                };
                await Results.Json(response, ApiJson.Options).ExecuteAsync(http);
                return;
            }

            //Streaming (server-sent events). Errors before the first byte are returned as normal JSON errors.
            bool started = false;
            async Task WriteAsync(object payload)
            {
                if (!started)
                {
                    started = true;
                    http.Response.StatusCode = StatusCodes.Status200OK;
                    http.Response.ContentType = "text/event-stream; charset=utf-8";
                    http.Response.Headers.CacheControl = "no-cache";
                    http.Response.Headers["X-Accel-Buffering"] = "no";
                }
                var json = JsonSerializer.Serialize(payload, ApiJson.Options);
                await http.Response.WriteAsync($"data: {json}\n\n", cancellationToken);
                await http.Response.Body.FlushAsync(cancellationToken);
            }

            ChatCompletionChunk Chunk(ChatDelta? delta, string? finishReason = null) => new()
            {
                Id = id,
                Created = created,
                Model = request.Model,
                Choices = delta == null ? [] : [new ChatChunkChoice { Index = 0, Delta = delta, FinishReason = finishReason }]
            };

            try
            {
                bool includeUsage = request.StreamOptions?.IncludeUsage == true;
                await using var enumerator = chat.RunAsync(request, cancellationToken).GetAsyncEnumerator(cancellationToken);

                //Wait for the first item so that errors (unknown model, context too long, ...) are reported as JSON.
                bool any = await enumerator.MoveNextAsync();
                await WriteAsync(Chunk(new ChatDelta { Role = "assistant", Content = "" }));

                GenerationStats? stats = null;
                int toolIndex = 0;
                while (any)
                {
                    switch (enumerator.Current)
                    {
                        case CompactionItem c:
                            {
                                var chunk = Chunk(null);
                                chunk.Compaction = c.Info;
                                await WriteAsync(chunk);
                                break;
                            }
                        case TextItem { Event.Kind: ChatEventKind.Reasoning } t:
                            await WriteAsync(Chunk(new ChatDelta { ReasoningContent = t.Event.Text }));
                            break;
                        case TextItem { Event.Kind: ChatEventKind.ToolCall } t:
                            {
                                var call = t.Event.Call!;
                                await WriteAsync(Chunk(new ChatDelta
                                {
                                    ToolCalls = [new ToolCall { Index = toolIndex++, Id = call.Id, Type = call.Type, Function = call.Function }]
                                }));
                                break;
                            }
                        case TextItem t:
                            await WriteAsync(Chunk(new ChatDelta { Content = t.Event.Text }));
                            break;
                        case DoneItem d:
                            stats = d.Stats;
                            break;
                    }
                    any = await enumerator.MoveNextAsync();
                }

                var final = Chunk(new ChatDelta(), stats?.FinishReason ?? "stop");
                final.Timings = ToTimings(stats);
                await WriteAsync(final);

                if (includeUsage)
                {
                    var usageChunk = Chunk(null);
                    usageChunk.Usage = ToUsage(stats);
                    await WriteAsync(usageChunk);
                }

                await http.Response.WriteAsync("data: [DONE]\n\n", cancellationToken);
                await http.Response.Body.FlushAsync(cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                //The client went away.
            }
            catch (Exception ex)
            {
                if (!started)
                {
                    await (ToError(ex) ?? Error(500, ex.Message, "server_error")).ExecuteAsync(http);
                    return;
                }
                var error = new ErrorResponse(ex.Message, "server_error");
                await http.Response.WriteAsync($"data: {JsonSerializer.Serialize(error, ApiJson.Options)}\n\n", CancellationToken.None);
                await http.Response.WriteAsync("data: [DONE]\n\n", CancellationToken.None);
            }
        }

        private static Usage? ToUsage(GenerationStats? stats) => stats == null ? null : new Usage
        {
            PromptTokens = stats.PromptTokens,
            CompletionTokens = stats.CompletionTokens,
            TotalTokens = stats.PromptTokens + stats.CompletionTokens,
            CompletionTokensDetails = new CompletionTokensDetails { ReasoningTokens = stats.ReasoningTokens }
        };

        private static Timings? ToTimings(GenerationStats? stats) => stats == null ? null : new Timings
        {
            PromptMs = Math.Round(stats.PromptMs, 1),
            GenerationMs = Math.Round(stats.GenerationMs, 1),
            TokensPerSecond = Math.Round(stats.TokensPerSecond, 2)
        };

        internal static async Task<(T? Value, IResult? Error)> ReadAsync<T>(HttpContext http) where T : class
        {
            try
            {
                var value = await JsonSerializer.DeserializeAsync<T>(http.Request.Body, ApiJson.Options, http.RequestAborted);
                return value == null ? (null, Error(400, "The request body is empty.")) : (value, null);
            }
            catch (JsonException ex)
            {
                return (null, Error(400, $"The request body is not valid: {ex.Message}"));
            }
        }

        internal static IResult Error(int status, string message, string type = "invalid_request_error", string? code = null, string? param = null)
            => Results.Json(new ErrorResponse(message, type, code, param), ApiJson.Options, statusCode: status);

        /// <summary>
        /// Maps known exceptions to OpenAI style errors; null for unexpected ones.
        /// </summary>
        internal static IResult? ToError(Exception ex) => ex switch
        {
            BadRequestException b => Error(400, b.Message, param: b.Param),
            ModelNotFoundException m => Error(404, m.Message, code: "model_not_found", param: "model"),
            ModelUnavailableException u => Error(503, u.Message, "server_error", "model_unavailable", "model"),
            ContextLengthExceededException c => Error(400, c.Message, code: "context_length_exceeded", param: "messages"),
            OperationCanceledException => Error(499, "The request was cancelled.", "server_error"),
            _ => Error(500, ex.Message, "server_error")
        };
    }
}
