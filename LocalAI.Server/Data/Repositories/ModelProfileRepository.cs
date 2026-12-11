using LocalAI.Server.Data.Models;
using NTDLS.SqliteDapperWrapper;

namespace LocalAI.Server.Data.Repositories
{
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
                profile.Description,
                profile.Path,
                profile.Variant,
                profile.ChatFormat,
                ReasoningMode = profile.ReasoningMode.ToString(),
                profile.ToolFormat,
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
}
