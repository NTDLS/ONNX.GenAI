using LocalAI.Core.Formats;
using LocalAI.Core.Inference;
using LocalAI.Core.Tools;
using LocalAI.Server.Data.Models;
using LocalAI.Server.Data.Repositories;
using LocalAI.Server.Markdown;
using LocalAI.Server.Inference;
using LocalAI.Server.OpenAi;
using Microsoft.Data.Sqlite;

namespace LocalAI.Server.Endpoints
{
    /// <summary>
    /// Management API used by the test page: stored prompts and model settings.
    /// </summary>
    public static class AdminEndpoints
    {
        public static void MapAdminEndpoints(this WebApplication app)
        {
            var api = app.MapGroup("/api");

            #region System prompts.

            api.MapGet("/system-prompts", (SystemPromptRepository repository) => Json(repository.List()));

            api.MapGet("/system-prompts/{id:int}", (int id, SystemPromptRepository repository)
                => repository.Get(id) is SystemPrompt prompt ? Json(prompt) : NotFound("system prompt", id));

            api.MapPost("/system-prompts", async (HttpContext http, SystemPromptRepository repository) =>
            {
                var (prompt, error) = await OpenAiEndpoints.ReadAsync<SystemPrompt>(http);
                if (error != null) return error;
                if (Invalid(prompt!.Name, prompt.Content) is IResult invalid) return invalid;
                return Save(() => { repository.Insert(prompt!); return Json(prompt!); });
            });

            api.MapPut("/system-prompts/{id:int}", async (int id, HttpContext http, SystemPromptRepository repository) =>
            {
                var (prompt, error) = await OpenAiEndpoints.ReadAsync<SystemPrompt>(http);
                if (error != null) return error;
                if (repository.Get(id) == null) return NotFound("system prompt", id);
                if (Invalid(prompt!.Name, prompt.Content) is IResult invalid) return invalid;
                prompt!.Id = id;
                return Save(() => { repository.Update(prompt!); return Json(repository.Get(id)!); });
            });

            api.MapDelete("/system-prompts/{id:int}", (int id, SystemPromptRepository repository) =>
            {
                repository.Delete(id);
                return Results.NoContent();
            });

            #endregion

            #region Compaction prompts.

            api.MapGet("/compaction-prompts", (CompactionPromptRepository repository) => Json(repository.List()));

            api.MapGet("/compaction-prompts/{id:int}", (int id, CompactionPromptRepository repository)
                => repository.Get(id) is CompactionPrompt prompt ? Json(prompt) : NotFound("compaction prompt", id));

            api.MapPost("/compaction-prompts", async (HttpContext http, CompactionPromptRepository repository) =>
            {
                var (prompt, error) = await OpenAiEndpoints.ReadAsync<CompactionPrompt>(http);
                if (error != null) return error;
                if (InvalidCompaction(prompt!) is IResult invalid) return invalid;
                return Save(() => { repository.Insert(prompt!); return Json(prompt!); });
            });

            api.MapPut("/compaction-prompts/{id:int}", async (int id, HttpContext http, CompactionPromptRepository repository) =>
            {
                var (prompt, error) = await OpenAiEndpoints.ReadAsync<CompactionPrompt>(http);
                if (error != null) return error;
                if (repository.Get(id) == null) return NotFound("compaction prompt", id);
                if (InvalidCompaction(prompt!) is IResult invalid) return invalid;
                prompt!.Id = id;
                return Save(() => { repository.Update(prompt!); return Json(repository.Get(id)!); });
            });

            api.MapDelete("/compaction-prompts/{id:int}", (int id, CompactionPromptRepository repository) =>
            {
                repository.Delete(id);
                return Results.NoContent();
            });

            #endregion

            #region Models.

            api.MapGet("/models", (ModelProfileRepository profiles, ModelLocator locator, ModelManager manager) =>
                Json(profiles.List().Select(o => new
                {
                    Profile = o,
                    Info = OpenAiEndpoints.ToModelInfo(o, locator, manager)
                })));

            api.MapGet("/formats", (FormatRegistry formats) => Json(new
            {
                ChatFormats = formats.ChatTemplateNames.Order(StringComparer.OrdinalIgnoreCase),
                ToolFormats = formats.ToolSyntaxNames.Order(StringComparer.OrdinalIgnoreCase).Prepend(FormatRegistry.NoTools),
                Families = formats.Families.Select(o => new
                {
                    o.Name,
                    ChatFormats = o.ChatTemplates.Select(t => t.Name),
                    ToolFormats = o.ToolSyntaxes.Select(t => t.Name)
                })
            }));

            api.MapPut("/models/{**id}", async (string id, HttpContext http, ModelProfileRepository profiles, FormatRegistry formats) =>
            {
                var (profile, error) = await OpenAiEndpoints.ReadAsync<ModelProfile>(http);
                if (error != null) return error;
                var existing = profiles.Get(id);
                if (existing == null) return NotFound("model", id);
                if (profile!.ContextLength < 512) return OpenAiEndpoints.Error(400, "context_length must be at least 512.", param: "context_length");
                if (profile.DefaultMaxTokens < 1) return OpenAiEndpoints.Error(400, "default_max_tokens must be at least 1.", param: "default_max_tokens");
                if (!formats.TryGetChatTemplate(profile.ChatFormat, out var template))
                    return OpenAiEndpoints.Error(400, $"chat_format must be one of: {string.Join(", ", formats.ChatTemplateNames)}.", param: "chat_format");
                if (!formats.TryGetToolSyntax(profile.ToolFormat, out var syntax))
                    return OpenAiEndpoints.Error(400, $"tool_format must be None or one of: {string.Join(", ", formats.ToolSyntaxNames)}.", param: "tool_format");
                //Store the registered spelling.
                profile.ChatFormat = template.Name;
                profile.ToolFormat = syntax?.Name ?? FormatRegistry.NoTools;
                profile.Id = existing.Id;
                if (string.IsNullOrWhiteSpace(profile.Path)) profile.Path = existing.Path;
                if (string.IsNullOrWhiteSpace(profile.DisplayName)) profile.DisplayName = existing.DisplayName;
                return Save(() => { profiles.Update(profile); return Json(profiles.Get(id)!); });
            });

            api.MapPost("/models/{id}/load", async (string id, ModelManager manager, CancellationToken cancellationToken) =>
            {
                try
                {
                    using var lease = await manager.AcquireAsync(id, cancellationToken);
                    return Json(new { id, loaded = true, load_seconds = Math.Round(lease.Model.LoadTime.TotalSeconds, 1), source = lease.Model.Resolved.Description });
                }
                catch (Exception ex) when (OpenAiEndpoints.ToError(ex) is IResult result)
                {
                    return result;
                }
            });

            api.MapPost("/models/{id}/unload", async (string id, ModelManager manager)
                => Json(new { id, unloaded = await manager.UnloadAsync(id) }));

            #endregion

            #region Settings.

            api.MapGet("/settings", (SettingRepository settings) => Json(settings.List()));

            api.MapPut("/settings/{name}", async (string name, HttpContext http, SettingRepository settings) =>
            {
                var (setting, error) = await OpenAiEndpoints.ReadAsync<Setting>(http);
                if (error != null) return error;
                return settings.Update(name, setting!.Value ?? string.Empty)
                    ? Json(settings.List().First(o => o.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                    : NotFound("setting", name);
            });

            #endregion

            #region Markdown.

            api.MapPost("/markdown", async (HttpContext http, MarkdownRenderer markdown) =>
            {
                var (request, error) = await OpenAiEndpoints.ReadAsync<MarkdownRequest>(http);
                if (error != null) return error;
                return Json(new { Html = request!.Texts.Select(markdown.ToHtml).ToList() });
            });

            #endregion

            #region Built-in tools.

            api.MapGet("/tools", (BuiltInTools tools) => Json(new { root = tools.Root, tools = tools.Definitions }));

            api.MapPost("/tools/execute", async (HttpContext http, BuiltInTools tools) =>
            {
                var (request, error) = await OpenAiEndpoints.ReadAsync<ToolExecuteRequest>(http);
                if (error != null) return error;
                var arguments = request!.Arguments switch
                {
                    null => "{}",
                    { ValueKind: System.Text.Json.JsonValueKind.String } text => text.GetString(),
                    { } value => value.GetRawText()
                };
                return Json(tools.Execute(request.Name, arguments, request.Workspace));
            });

            #endregion
        }

        private sealed class ToolExecuteRequest
        {
            public string Name { get; set; } = string.Empty;
            /// <summary>A JSON object, or a string holding one (as in a tool call).</summary>
            public System.Text.Json.JsonElement? Arguments { get; set; }
            /// <summary>The chat's workspace folder, where relative paths start; empty uses App_Data\Workspace.</summary>
            public string? Workspace { get; set; }
        }

        private static IResult Json(object value) => Results.Json(value, ApiJson.Options);

        private static IResult NotFound(string what, object id)
            => OpenAiEndpoints.Error(404, $"The {what} '{id}' does not exist.", code: "not_found");

        private static IResult? Invalid(string name, string content)
        {
            if (string.IsNullOrWhiteSpace(name)) return OpenAiEndpoints.Error(400, "A name is required.", param: "name");
            if (string.IsNullOrWhiteSpace(content)) return OpenAiEndpoints.Error(400, "The prompt text is required.", param: "content");
            return null;
        }

        private static IResult? InvalidCompaction(CompactionPrompt prompt)
        {
            if (Invalid(prompt.Name, prompt.SystemPrompt) is IResult invalid) return invalid;
            if (string.IsNullOrWhiteSpace(prompt.InstructionTemplate) || !prompt.InstructionTemplate.Contains("{transcript}"))
                return OpenAiEndpoints.Error(400, "The instruction template must contain {transcript}.", param: "instruction_template");
            return null;
        }

        private static IResult Save(Func<IResult> save)
        {
            try
            {
                return save();
            }
            catch (SqliteException ex) when (ex.SqliteErrorCode == 19)
            {
                return OpenAiEndpoints.Error(409, "A prompt with that name already exists.", code: "conflict", param: "name");
            }
        }
    }
}
