using LocalAI.Server.Data.Models;
using NTDLS.SqliteDapperWrapper;

namespace LocalAI.Server.Data.Repositories
{
    /// <summary>
    /// The system prompts that can be chosen for a chat.
    /// </summary>
    public sealed class SystemPromptRepository(SqliteManagedFactory dbFactory)
    {
        public List<SystemPrompt> List()
            => dbFactory.Query<SystemPrompt>(@"Scripts\SystemPrompt\List.sql").ToList();

        public SystemPrompt? Get(int id)
            => dbFactory.QuerySingleOrDefault<SystemPrompt>(@"Scripts\SystemPrompt\Get.sql", new { Id = id });

        public int Insert(SystemPrompt prompt)
        {
            prompt.CreatedUtc = prompt.ModifiedUtc = DateTime.UtcNow;
            prompt.Id = dbFactory.ExecuteScalar<int>(@"Scripts\SystemPrompt\Insert.sql", prompt);
            return prompt.Id;
        }

        public void Update(SystemPrompt prompt)
        {
            prompt.ModifiedUtc = DateTime.UtcNow;
            dbFactory.Execute(@"Scripts\SystemPrompt\Update.sql", prompt);
        }

        public void Delete(int id)
            => dbFactory.Execute(@"Scripts\SystemPrompt\Delete.sql", new { Id = id });
    }

    /// <summary>
    /// The prompts used to compact (summarize) conversations.
    /// </summary>
    public sealed class CompactionPromptRepository(SqliteManagedFactory dbFactory)
    {
        public List<CompactionPrompt> List()
            => dbFactory.Query<CompactionPrompt>(@"Scripts\CompactionPrompt\List.sql").ToList();

        public CompactionPrompt? Get(int id)
            => dbFactory.QuerySingleOrDefault<CompactionPrompt>(@"Scripts\CompactionPrompt\Get.sql", new { Id = id });

        public int Insert(CompactionPrompt prompt)
        {
            prompt.CreatedUtc = prompt.ModifiedUtc = DateTime.UtcNow;
            prompt.Id = dbFactory.ExecuteScalar<int>(@"Scripts\CompactionPrompt\Insert.sql", prompt);
            return prompt.Id;
        }

        public void Update(CompactionPrompt prompt)
        {
            prompt.ModifiedUtc = DateTime.UtcNow;
            dbFactory.Execute(@"Scripts\CompactionPrompt\Update.sql", prompt);
        }

        public void Delete(int id)
            => dbFactory.Execute(@"Scripts\CompactionPrompt\Delete.sql", new { Id = id });
    }

    /// <summary>
    /// The models served by the API.
    /// </summary>
    public sealed class ModelProfileRepository(SqliteManagedFactory dbFactory)
    {
        public List<ModelProfile> List()
            => dbFactory.Query<ModelProfile>(@"Scripts\ModelProfile\List.sql").ToList();

        public ModelProfile? Get(string id)
            => dbFactory.QuerySingleOrDefault<ModelProfile>(@"Scripts\ModelProfile\Get.sql", new { Id = id });

        public void Update(ModelProfile profile)
            => dbFactory.Execute(@"Scripts\ModelProfile\Update.sql", new
            {
                profile.Id,
                profile.DisplayName,
                profile.Path,
                profile.Variant,
                ChatFormat = profile.ChatFormat.ToString(),
                ReasoningMode = profile.ReasoningMode.ToString(),
                ToolFormat = profile.ToolFormat.ToString(),
                profile.ContextLength,
                profile.DefaultMaxTokens,
                profile.Temperature,
                profile.TopP,
                profile.TopK,
                profile.RepetitionPenalty,
                profile.SystemPromptId,
                profile.CompactionPromptId,
                profile.IsEnabled,
                profile.SortOrder
            });
    }

    /// <summary>
    /// Server-wide settings.
    /// </summary>
    public sealed class SettingRepository(SqliteManagedFactory dbFactory)
    {
        public List<Setting> List()
            => dbFactory.Query<Setting>(@"Scripts\Setting\List.sql").ToList();

        public string? Get(string name)
            => dbFactory.QuerySingleOrDefault<string>(@"Scripts\Setting\GetValue.sql", new { Name = name });

        public int GetInt(string name, int defaultValue)
            => int.TryParse(Get(name), out var value) ? value : defaultValue;

        /// <summary>Returns false when there is no such setting.</summary>
        public bool Update(string name, string value)
        {
            if (Get(name) == null) return false;
            dbFactory.Execute(@"Scripts\Setting\Update.sql", new { Name = name, Value = value });
            return true;
        }
    }
}
