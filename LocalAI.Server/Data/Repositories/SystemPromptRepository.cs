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
}
